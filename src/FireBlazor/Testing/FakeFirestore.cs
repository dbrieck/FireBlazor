using System.Linq.Expressions;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace FireBlazor.Testing;

/// <summary>
/// In-memory fake implementation of IFirestore for testing.
/// </summary>
/// <remarks>
/// This fake is designed for single-threaded unit tests.
/// It is NOT thread-safe for concurrent access from multiple threads.
/// Note: Query methods (Where, OrderBy) are no-ops in this fake implementation.
/// </remarks>
public sealed class FakeFirestore : IFirestore
{
    private readonly Dictionary<string, JsonElement> _documents = new();
    private readonly Dictionary<string, List<Action<string>>> _documentListeners = new();
    private readonly Dictionary<string, List<Action<string>>> _collectionListeners = new();
    private readonly Dictionary<string, List<Action<string>>> _collectionGroupListeners = new();
    private FirebaseError? _simulatedError;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    // Reads mirror the WASM read path for Timestamp-typed fields: a server timestamp the fake stores (an ISO string)
    // or a {seconds, nanoseconds} map reads into Google.Cloud.Firestore.Timestamp, as FirestoreJsonOptions does.
    private static readonly JsonSerializerOptions ReadJsonOptions = new(JsonOptions)
    {
        Converters = { new FirestoreCloudTimestampJsonConverter() }
    };

    private static readonly JsonSerializerOptions JsonOptionsWithFieldValue = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new FieldValueConverter() }
    };

    public ICollectionReference<T> Collection<T>(string path) where T : class
    {
        return new FakeCollectionReference<T>(this, path);
    }

    public ICollectionGroupReference<T> CollectionGroup<T>(string collectionId) where T : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(collectionId);
        if (collectionId.Contains('/'))
        {
            throw new ArgumentException(
                "Collection group id must be a single collection segment, not a path.",
                nameof(collectionId));
        }

        return new FakeCollectionGroupReference<T>(this, collectionId);
    }

    /// <summary>Number of times <see cref="ClearPersistenceAsync"/> has been called.</summary>
    public int ClearPersistenceCallCount { get; private set; }

    public Task<Result<Unit>> ClearPersistenceAsync()
    {
        ClearPersistenceCallCount++;

        if (TryConsumeSimulatedError(out var error))
            return Task.FromResult(Result<Unit>.Failure(error!));

        _documents.Clear();
        return Task.FromResult(Result<Unit>.Success(Unit.Value));
    }

    public Task<Result<Unit>> BatchAsync(Action<IWriteBatch> operations)
    {
        if (TryConsumeSimulatedError(out var error))
            return Task.FromResult(Result<Unit>.Failure(error!));

        var batch = new FakeWriteBatch(this);
        operations(batch);
        return Task.FromResult(Result<Unit>.Success(Unit.Value));
    }

    private Action? _beforeNextTransactionBody;

    /// <summary>
    /// Test seam: runs the given action exactly once, immediately before the next
    /// <see cref="TransactionAsync{T}"/> body executes, then clears it. Simulates a concurrent write that
    /// commits between a caller's pre-transaction reads and the transaction's own reads — the window an
    /// optimistic-concurrency guard inside the transaction must detect. No-op in production Firestore.
    /// </summary>
    public void RunBeforeNextTransaction(Action action) => _beforeNextTransactionBody = action;

    public Task<Result<T>> TransactionAsync<T>(Func<ITransaction, Task<T>> operations)
    {
        if (TryConsumeSimulatedError(out var error))
            return Task.FromResult(Result<T>.Failure(error!));

        var interleave = _beforeNextTransactionBody;
        _beforeNextTransactionBody = null;
        interleave?.Invoke();

        var transaction = new FakeTransaction(this);
        var result = operations(transaction).Result;
        return Task.FromResult(Result<T>.Success(result));
    }

    /// <summary>
    /// Seeds data into the fake Firestore.
    /// </summary>
    public void SeedData<T>(string collectionPath, Dictionary<string, T> documents) where T : class
    {
        foreach (var (id, data) in documents)
        {
            var path = $"{collectionPath}/{id}";
            var json = JsonSerializer.SerializeToElement(data, JsonOptions);
            _documents[path] = json;
        }
    }

    /// <summary>
    /// Seeds data into the fake Firestore using an array of documents.
    /// Documents must have an Id property to determine the document ID.
    /// </summary>
    public void SeedData<T>(string collectionPath, IEnumerable<T> documents) where T : class
    {
        foreach (var data in documents)
        {
            var idProperty = typeof(T).GetProperty("Id");
            var id = idProperty?.GetValue(data)?.ToString() ?? Guid.NewGuid().ToString();
            var path = $"{collectionPath}/{id}";
            var json = JsonSerializer.SerializeToElement(data, JsonOptions);
            _documents[path] = json;
        }
    }

    /// <summary>
    /// Simulates an error for the next operation.
    /// </summary>
    public void SimulateError(FirebaseError error)
    {
        _simulatedError = error;
    }

    /// <summary>
    /// Resets all state.
    /// </summary>
    public void Reset()
    {
        _documents.Clear();
        _documentListeners.Clear();
        _collectionListeners.Clear();
        _collectionGroupListeners.Clear();
        _simulatedError = null;
    }

    internal bool TryConsumeSimulatedError(out FirebaseError? error)
    {
        error = _simulatedError;
        _simulatedError = null;
        return error != null;
    }

    internal void SetDocument(string path, object data)
    {
        // Serialize with FieldValue support and resolve sentinels, as the real SDK does on set().
        var json = JsonSerializer.SerializeToElement(data, JsonOptionsWithFieldValue);
        if (JsonNode.Parse(json.GetRawText()) is JsonObject fields)
        {
            var resolved = new JsonObject();
            ApplyFields(resolved, fields);
            json = JsonSerializer.SerializeToElement(resolved, JsonOptions);
        }
        _documents[path] = json;
        NotifyDocumentListeners(path);
        NotifyCollectionListeners(path);
        NotifyCollectionGroupListeners(path);
    }

    internal T? GetDocument<T>(string path) where T : class
    {
        if (_documents.TryGetValue(path, out var json))
        {
            return JsonSerializer.Deserialize<T>(json.GetRawText(), ReadJsonOptions);
        }
        return null;
    }

    internal bool DocumentExists(string path) => _documents.ContainsKey(path);

    internal void DeleteDocument(string path)
    {
        _documents.Remove(path);
        NotifyDocumentListeners(path);
        NotifyCollectionListeners(path);
        NotifyCollectionGroupListeners(path);
    }

    internal void UpdateDocument(string path, object fields)
    {
        // Serialize the update fields with FieldValue support
        var updateJson = JsonSerializer.SerializeToElement(fields, JsonOptionsWithFieldValue);

        // Get the existing document or create empty object
        JsonObject existing;
        if (_documents.TryGetValue(path, out var existingDoc))
        {
            existing = JsonNode.Parse(existingDoc.GetRawText())?.AsObject() ?? new JsonObject();
        }
        else
        {
            existing = new JsonObject();
        }

        // Parse the update as a JsonObject
        var updateNode = JsonNode.Parse(updateJson.GetRawText())?.AsObject();
        if (updateNode == null)
        {
            return;
        }

        // Apply each field from the update, processing FieldValues
        ApplyFields(existing, updateNode);

        // Store the merged document
        var mergedJson = JsonSerializer.SerializeToElement(existing, JsonOptions);
        _documents[path] = mergedJson;
        NotifyDocumentListeners(path);
        NotifyCollectionListeners(path);
        NotifyCollectionGroupListeners(path);
    }

    /// <summary>
    /// Writes <paramref name="fields"/> onto <paramref name="document"/>, applying FieldValue sentinels at any
    /// depth. A nested map replaces the existing value (Firestore semantics for a non-dotted key), with its own
    /// sentinels resolved inside the new map.
    /// </summary>
    private static void ApplyFields(JsonObject document, JsonObject fields)
    {
        foreach (var prop in fields)
        {
            var fieldName = prop.Key;
            var fieldValue = prop.Value;

            if (IsFieldValueSentinel(fieldValue, out var fieldValueType, out var data))
            {
                ApplyFieldValue(document, fieldName, fieldValueType, data);
            }
            else if (fieldValue is JsonObject map)
            {
                var resolved = new JsonObject();
                ApplyFields(resolved, map);
                document[fieldName] = resolved;
            }
            else
            {
                // Regular field update - replace the value
                document[fieldName] = fieldValue?.DeepClone();
            }
        }
    }

    private static bool IsFieldValueSentinel(JsonNode? node, out string type, out JsonNode? data)
    {
        type = string.Empty;
        data = null;

        if (node is not JsonObject obj)
            return false;

        if (!obj.TryGetPropertyValue("__fieldValue__", out var typeNode) || typeNode == null)
            return false;

        type = typeNode.GetValue<string>();
        data = obj;
        return true;
    }

    private static void ApplyFieldValue(JsonObject document, string fieldName, string fieldValueType, JsonNode? data)
    {
        switch (fieldValueType)
        {
            case "serverTimestamp":
                document[fieldName] = DateTime.UtcNow.ToString("O");
                break;

            case "timestamp":
                // Preserve seconds/nanoseconds so WASM timestamp writes round-trip in unit tests.
                if (data is JsonObject tsObj
                    && tsObj.TryGetPropertyValue("seconds", out var secNode)
                    && secNode is not null)
                {
                    var nanos = 0;
                    if (tsObj.TryGetPropertyValue("nanoseconds", out var nanoNode) && nanoNode is not null)
                    {
                        nanos = nanoNode.GetValue<int>();
                    }

                    document[fieldName] = new JsonObject
                    {
                        ["seconds"] = secNode.GetValue<long>(),
                        ["nanoseconds"] = nanos,
                    };
                }
                break;

            case "increment":
                ApplyIncrement(document, fieldName, data);
                break;

            case "arrayUnion":
                ApplyArrayUnion(document, fieldName, data);
                break;

            case "arrayRemove":
                ApplyArrayRemove(document, fieldName, data);
                break;

            case "delete":
                document.Remove(fieldName);
                break;
        }
    }

    private static void ApplyIncrement(JsonObject document, string fieldName, JsonNode? data)
    {
        if (data is not JsonObject dataObj)
            return;

        if (!dataObj.TryGetPropertyValue("value", out var valueNode) || valueNode == null)
            return;

        var incrementBy = valueNode.GetValue<double>();

        double currentValue = 0;
        if (document.TryGetPropertyValue(fieldName, out var existingNode) && existingNode != null)
        {
            currentValue = existingNode.GetValue<double>();
        }

        document[fieldName] = currentValue + incrementBy;
    }

    private static void ApplyArrayUnion(JsonObject document, string fieldName, JsonNode? data)
    {
        if (data is not JsonObject dataObj)
            return;

        if (!dataObj.TryGetPropertyValue("elements", out var elementsNode) || elementsNode is not JsonArray elementsToAdd)
            return;

        // Get existing array or create new one
        JsonArray existingArray;
        if (document.TryGetPropertyValue(fieldName, out var existingNode) && existingNode is JsonArray arr)
        {
            existingArray = arr;
        }
        else
        {
            existingArray = new JsonArray();
            document[fieldName] = existingArray;
        }

        // Add elements that don't already exist
        foreach (var element in elementsToAdd)
        {
            var elementStr = element?.ToJsonString();
            var exists = existingArray.Any(e => e?.ToJsonString() == elementStr);
            if (!exists)
            {
                existingArray.Add(element?.DeepClone());
            }
        }
    }

    private static void ApplyArrayRemove(JsonObject document, string fieldName, JsonNode? data)
    {
        if (data is not JsonObject dataObj)
            return;

        if (!dataObj.TryGetPropertyValue("elements", out var elementsNode) || elementsNode is not JsonArray elementsToRemove)
            return;

        // Get existing array
        if (!document.TryGetPropertyValue(fieldName, out var existingNode) || existingNode is not JsonArray existingArray)
            return;

        // Build set of elements to remove
        var toRemoveSet = new HashSet<string>(
            elementsToRemove.Select(e => e?.ToJsonString() ?? ""));

        // Create new array without the elements to remove
        var newArray = new JsonArray();
        foreach (var element in existingArray)
        {
            var elementStr = element?.ToJsonString();
            if (!toRemoveSet.Contains(elementStr ?? ""))
            {
                newArray.Add(element?.DeepClone());
            }
        }

        document[fieldName] = newArray;
    }

    internal IEnumerable<(string Path, T? Data)> GetCollection<T>(string collectionPath) where T : class
    {
        var prefix = collectionPath + "/";
        foreach (var (path, json) in _documents)
        {
            if (path.StartsWith(prefix) && !path.Substring(prefix.Length).Contains('/'))
            {
                var data = JsonSerializer.Deserialize<T>(json.GetRawText(), ReadJsonOptions);
                yield return (path, data);
            }
        }
    }

    internal IEnumerable<(string Path, T? Data)> GetCollectionGroup<T>(string collectionId) where T : class
    {
        foreach (var (path, json) in _documents)
        {
            if (!IsDocumentInCollectionGroup(path, collectionId))
            {
                continue;
            }

            var data = JsonSerializer.Deserialize<T>(json.GetRawText(), ReadJsonOptions);
            yield return (path, data);
        }
    }

    internal static bool IsDocumentInCollectionGroup(string documentPath, string collectionId)
    {
        var segments = documentPath.Split('/');
        return segments.Length >= 2 && segments[^2] == collectionId;
    }

    internal List<JsonElement> GetDocumentsRaw(IEnumerable<string> documentPaths)
    {
        var result = new List<JsonElement>();
        foreach (var path in documentPaths)
        {
            if (_documents.TryGetValue(path, out var json))
            {
                result.Add(json);
            }
        }
        return result;
    }

    internal void SubscribeToDocument(string path, Action<string> callback)
    {
        if (!_documentListeners.ContainsKey(path))
            _documentListeners[path] = [];
        _documentListeners[path].Add(callback);
    }

    internal void UnsubscribeFromDocument(string path, Action<string> callback)
    {
        if (_documentListeners.TryGetValue(path, out var listeners))
            listeners.Remove(callback);
    }

    internal void SubscribeToCollection(string path, Action<string> callback)
    {
        if (!_collectionListeners.ContainsKey(path))
            _collectionListeners[path] = [];
        _collectionListeners[path].Add(callback);
    }

    internal void SubscribeToCollectionGroup(string collectionId, Action<string> callback)
    {
        if (!_collectionGroupListeners.ContainsKey(collectionId))
            _collectionGroupListeners[collectionId] = [];
        _collectionGroupListeners[collectionId].Add(callback);
    }

    internal void UnsubscribeFromCollectionGroup(string collectionId, Action<string> callback)
    {
        if (_collectionGroupListeners.TryGetValue(collectionId, out var listeners))
            listeners.Remove(callback);
    }

    internal void UnsubscribeFromCollection(string path, Action<string> callback)
    {
        if (_collectionListeners.TryGetValue(path, out var listeners))
            listeners.Remove(callback);
    }

    private void NotifyDocumentListeners(string path)
    {
        if (_documentListeners.TryGetValue(path, out var listeners))
        {
            foreach (var listener in listeners.ToList())
                listener(path);
        }
    }

    private void NotifyCollectionListeners(string documentPath)
    {
        var collectionPath = documentPath.Contains('/')
            ? documentPath.Substring(0, documentPath.LastIndexOf('/'))
            : documentPath;

        if (_collectionListeners.TryGetValue(collectionPath, out var listeners))
        {
            foreach (var listener in listeners.ToList())
                listener(collectionPath);
        }
    }

    private void NotifyCollectionGroupListeners(string documentPath)
    {
        var segments = documentPath.Split('/');
        if (segments.Length < 2)
        {
            return;
        }

        var collectionId = segments[^2];
        if (_collectionGroupListeners.TryGetValue(collectionId, out var listeners))
        {
            foreach (var listener in listeners.ToList())
                listener(collectionId);
        }
    }
}

/// <summary>
/// Fake implementation of ICollectionReference for testing.
/// </summary>
/// <remarks>
/// <para>
/// This implementation supports Where, OrderBy, Take, Skip, and cursor pagination methods.
/// </para>
/// <para>
/// <b>Cursor Limitation:</b> When using multiple OrderBy fields with cursor methods
/// (StartAt, StartAfter, EndAt, EndBefore), only the first OrderBy field is used for
/// cursor comparison. This is a simplification for testing purposes. The actual
/// Firebase Firestore implementation correctly handles multi-field cursors.
/// </para>
/// </remarks>
/// <typeparam name="T">The document type.</typeparam>
internal sealed class FakeCollectionReference<T> : ICollectionReference<T> where T : class
{
    private readonly FakeFirestore _firestore;
    private readonly string _path;
    private readonly List<Func<T, bool>> _wherePredicates = [];
    private readonly List<(string Field, bool Descending)> _orderByFields = [];
    private int? _limit;
    private int? _skip;
    private object[]? _startAt;
    private object[]? _startAfter;
    private object[]? _endAt;
    private object[]? _endBefore;

    public FakeCollectionReference(FakeFirestore firestore, string path)
    {
        _firestore = firestore;
        _path = path;
    }

    private FakeCollectionReference(
        FakeFirestore firestore,
        string path,
        List<Func<T, bool>> wherePredicates,
        List<(string Field, bool Descending)> orderByFields,
        int? limit,
        int? skip,
        object[]? startAt,
        object[]? startAfter,
        object[]? endAt,
        object[]? endBefore)
    {
        _firestore = firestore;
        _path = path;
        _wherePredicates = [.. wherePredicates];
        _orderByFields = [.. orderByFields];
        _limit = limit;
        _skip = skip;
        _startAt = startAt;
        _startAfter = startAfter;
        _endAt = endAt;
        _endBefore = endBefore;
    }

    public ICollectionReference<T> Where(Expression<Func<T, bool>> predicate)
    {
        var compiled = predicate.Compile();
        return new FakeCollectionReference<T>(_firestore, _path, [.. _wherePredicates, compiled], _orderByFields,
            _limit, _skip, _startAt, _startAfter, _endAt, _endBefore);
    }

    public ICollectionReference<T> OrderBy<TKey>(Expression<Func<T, TKey>> keySelector)
    {
        var memberName = GetMemberName(keySelector);
        return new FakeCollectionReference<T>(_firestore, _path, _wherePredicates, [.. _orderByFields, (memberName, false)],
            _limit, _skip, _startAt, _startAfter, _endAt, _endBefore);
    }

    public ICollectionReference<T> OrderByDescending<TKey>(Expression<Func<T, TKey>> keySelector)
    {
        var memberName = GetMemberName(keySelector);
        return new FakeCollectionReference<T>(_firestore, _path, _wherePredicates, [.. _orderByFields, (memberName, true)],
            _limit, _skip, _startAt, _startAfter, _endAt, _endBefore);
    }

    public ICollectionReference<T> OrderByDocumentId()
    {
        return new FakeCollectionReference<T>(_firestore, _path, _wherePredicates, [.. _orderByFields, ("__documentId__", false)],
            _limit, _skip, _startAt, _startAfter, _endAt, _endBefore);
    }

    public ICollectionReference<T> Take(int count)
    {
        return new FakeCollectionReference<T>(_firestore, _path, _wherePredicates, _orderByFields,
            count, _skip, _startAt, _startAfter, _endAt, _endBefore);
    }

    public ICollectionReference<T> Skip(int count)
    {
        return new FakeCollectionReference<T>(_firestore, _path, _wherePredicates, _orderByFields,
            _limit, count, _startAt, _startAfter, _endAt, _endBefore);
    }

    public IDocumentReference<T> Document(string id)
    {
        return new FakeDocumentReference<T>(_firestore, $"{_path}/{id}");
    }

    public Task<Result<IReadOnlyList<DocumentSnapshot<T>>>> GetAsync()
    {
        // Validate: cursors require orderBy (Firestore requirement)
        var hasCursors = _startAt != null || _startAfter != null || _endAt != null || _endBefore != null;
        if (hasCursors && _orderByFields.Count == 0)
        {
            throw new InvalidOperationException(
                "Cursor methods (StartAt, StartAfter, EndAt, EndBefore) require OrderBy to be specified first. " +
                "Firestore cursors are based on field values in the order specified by OrderBy clauses.");
        }

        if (_firestore.TryConsumeSimulatedError(out var error))
            return Task.FromResult(Result<IReadOnlyList<DocumentSnapshot<T>>>.Failure(error!));

        var snapshots = RunQuery().Select(d => new DocumentSnapshot<T>
        {
            Id = d.Path.Split('/').Last(),
            Path = d.Path,
            Exists = true,
            Data = d.Data,
            Metadata = new SnapshotMetadata { IsFromCache = false, HasPendingWrites = false }
        }).ToList();

        return Task.FromResult(Result<IReadOnlyList<DocumentSnapshot<T>>>.Success(snapshots));
    }

    /// <summary>
    /// The documents this query matches, after where, ordering, cursors, skip and limit. Shared by
    /// <see cref="GetAsync"/> and <see cref="Aggregate"/> so an aggregate counts exactly what a read returns.
    /// </summary>
    internal List<(string Path, T? Data)> RunQuery()
    {
        IEnumerable<(string Path, T? Data)> docs = _firestore.GetCollection<T>(_path);

        // Apply where predicates
        foreach (var predicate in _wherePredicates)
        {
            docs = docs.Where(d => d.Data != null && predicate(d.Data));
        }

        // Convert to list for sorting
        var docList = docs.Where(d => d.Data != null).ToList();

        // Apply ordering
        if (_orderByFields.Count > 0)
        {
            docList = ApplyOrdering(docList);
        }

        // Apply cursor-based filtering
        docList = ApplyCursors(docList);

        // Apply skip and limit
        IEnumerable<(string Path, T? Data)> result = docList;
        if (_skip.HasValue)
            result = result.Skip(_skip.Value);
        if (_limit.HasValue)
            result = result.Take(_limit.Value);

        return result.ToList();
    }

    private List<(string Path, T? Data)> ApplyOrdering(List<(string Path, T? Data)> docs)
    {
        if (_orderByFields.Count == 0)
            return docs;

        IOrderedEnumerable<(string Path, T? Data)>? ordered = null;

        foreach (var (field, descending) in _orderByFields)
        {
            if (string.Equals(field, "__documentId__", StringComparison.Ordinal))
            {
                string DocId(string path) => path.Split('/', StringSplitOptions.RemoveEmptyEntries)[^1];

                if (ordered == null)
                {
                    ordered = descending
                        ? docs.OrderByDescending(d => DocId(d.Path), StringComparer.Ordinal)
                        : docs.OrderBy(d => DocId(d.Path), StringComparer.Ordinal);
                }
                else
                {
                    ordered = descending
                        ? ordered.ThenByDescending(d => DocId(d.Path), StringComparer.Ordinal)
                        : ordered.ThenBy(d => DocId(d.Path), StringComparer.Ordinal);
                }

                continue;
            }

            var prop = typeof(T).GetProperty(field);
            if (prop == null) continue;

            if (ordered == null)
            {
                ordered = descending
                    ? docs.OrderByDescending(d => prop.GetValue(d.Data))
                    : docs.OrderBy(d => prop.GetValue(d.Data));
            }
            else
            {
                ordered = descending
                    ? ordered.ThenByDescending(d => prop.GetValue(d.Data))
                    : ordered.ThenBy(d => prop.GetValue(d.Data));
            }
        }

        return ordered?.ToList() ?? docs;
    }

    private List<(string Path, T? Data)> ApplyCursors(List<(string Path, T? Data)> docs)
    {
        if (_orderByFields.Count == 0)
            return docs;

        // Get the first orderBy field for cursor comparison
        var (orderField, descending) = _orderByFields[0];
        var prop = typeof(T).GetProperty(orderField);
        if (prop == null)
            return docs;

        var result = new List<(string Path, T? Data)>();

        foreach (var doc in docs)
        {
            if (doc.Data == null) continue;

            var value = prop.GetValue(doc.Data);
            var comparable = value as IComparable;

            bool passesStartAt = true;
            bool passesStartAfter = true;
            bool passesEndAt = true;
            bool passesEndBefore = true;

            if (_startAt != null && _startAt.Length > 0)
            {
                var cursorValue = _startAt[0] as IComparable;
                if (comparable != null && cursorValue != null)
                {
                    var comparison = comparable.CompareTo(cursorValue);
                    passesStartAt = descending ? comparison <= 0 : comparison >= 0;
                }
            }

            if (_startAfter != null && _startAfter.Length > 0)
            {
                var cursorValue = _startAfter[0] as IComparable;
                if (comparable != null && cursorValue != null)
                {
                    var comparison = comparable.CompareTo(cursorValue);
                    passesStartAfter = descending ? comparison < 0 : comparison > 0;
                }
            }

            if (_endAt != null && _endAt.Length > 0)
            {
                var cursorValue = _endAt[0] as IComparable;
                if (comparable != null && cursorValue != null)
                {
                    var comparison = comparable.CompareTo(cursorValue);
                    passesEndAt = descending ? comparison >= 0 : comparison <= 0;
                }
            }

            if (_endBefore != null && _endBefore.Length > 0)
            {
                var cursorValue = _endBefore[0] as IComparable;
                if (comparable != null && cursorValue != null)
                {
                    var comparison = comparable.CompareTo(cursorValue);
                    passesEndBefore = descending ? comparison > 0 : comparison < 0;
                }
            }

            if (passesStartAt && passesStartAfter && passesEndAt && passesEndBefore)
            {
                result.Add(doc);
            }
        }

        return result;
    }

    public Task<Result<DocumentReference>> AddAsync(T data)
    {
        if (_firestore.TryConsumeSimulatedError(out var error))
            return Task.FromResult(Result<DocumentReference>.Failure(error!));

        var id = Guid.NewGuid().ToString();
        var path = $"{_path}/{id}";
        _firestore.SetDocument(path, data);
        return Task.FromResult(Result<DocumentReference>.Success(new DocumentReference { Id = id, Path = path }));
    }

    public Func<ValueTask> OnSnapshot(Action<IReadOnlyList<DocumentSnapshot<T>>> onNext, Action<Exception>? onError = null)
    {
        void Handler(string _) => onNext(GetAsync().Result.Value);

        _firestore.SubscribeToCollection(_path, Handler);

        // Emit initial snapshot
        onNext(GetAsync().Result.Value);

        return () =>
        {
            _firestore.UnsubscribeFromCollection(_path, Handler);
            return ValueTask.CompletedTask;
        };
    }

    public IAggregateQuery Aggregate()
    {
        // Firestore aggregates the whole query (where, order, cursors, limit), so the fake does too.
        return new FakeAggregateQuery<T>(_firestore, () => RunQuery().Select(d => d.Path).ToList());
    }

    public ICollectionReference<T> StartAt(params object[] fieldValues)
    {
        ArgumentNullException.ThrowIfNull(fieldValues);
        if (fieldValues.Length == 0)
            throw new ArgumentException("At least one field value is required", nameof(fieldValues));

        return new FakeCollectionReference<T>(_firestore, _path, _wherePredicates, _orderByFields,
            _limit, _skip, fieldValues, _startAfter, _endAt, _endBefore);
    }

    public ICollectionReference<T> StartAfter(params object[] fieldValues)
    {
        ArgumentNullException.ThrowIfNull(fieldValues);
        if (fieldValues.Length == 0)
            throw new ArgumentException("At least one field value is required", nameof(fieldValues));

        return new FakeCollectionReference<T>(_firestore, _path, _wherePredicates, _orderByFields,
            _limit, _skip, _startAt, fieldValues, _endAt, _endBefore);
    }

    public ICollectionReference<T> EndAt(params object[] fieldValues)
    {
        ArgumentNullException.ThrowIfNull(fieldValues);
        if (fieldValues.Length == 0)
            throw new ArgumentException("At least one field value is required", nameof(fieldValues));

        return new FakeCollectionReference<T>(_firestore, _path, _wherePredicates, _orderByFields,
            _limit, _skip, _startAt, _startAfter, fieldValues, _endBefore);
    }

    public ICollectionReference<T> EndBefore(params object[] fieldValues)
    {
        ArgumentNullException.ThrowIfNull(fieldValues);
        if (fieldValues.Length == 0)
            throw new ArgumentException("At least one field value is required", nameof(fieldValues));

        return new FakeCollectionReference<T>(_firestore, _path, _wherePredicates, _orderByFields,
            _limit, _skip, _startAt, _startAfter, _endAt, fieldValues);
    }

    private static string GetMemberName<TKey>(Expression<Func<T, TKey>> keySelector)
    {
        if (keySelector.Body is MemberExpression memberExpr)
            return memberExpr.Member.Name;

        throw new ArgumentException("Expression must be a member access expression", nameof(keySelector));
    }
}

/// <summary>
/// Fake implementation of ICollectionGroupReference for testing.
/// </summary>
internal sealed class FakeCollectionGroupReference<T> : ICollectionGroupReference<T> where T : class
{
    private readonly FakeFirestore _firestore;
    private readonly string _collectionId;
    private readonly List<Func<T, bool>> _wherePredicates = [];
    private readonly List<(string Field, bool Descending)> _orderByFields = [];
    private int? _limit;
    private object[]? _startAt;
    private object[]? _startAfter;
    private object[]? _endAt;
    private object[]? _endBefore;

    public FakeCollectionGroupReference(FakeFirestore firestore, string collectionId)
    {
        _firestore = firestore;
        _collectionId = collectionId;
    }

    private FakeCollectionGroupReference(
        FakeFirestore firestore,
        string collectionId,
        List<Func<T, bool>> wherePredicates,
        List<(string Field, bool Descending)> orderByFields,
        int? limit,
        object[]? startAt,
        object[]? startAfter,
        object[]? endAt = null,
        object[]? endBefore = null)
    {
        _firestore = firestore;
        _collectionId = collectionId;
        _wherePredicates = [.. wherePredicates];
        _orderByFields = [.. orderByFields];
        _limit = limit;
        _startAt = startAt;
        _startAfter = startAfter;
        _endAt = endAt;
        _endBefore = endBefore;
    }

    public ICollectionGroupReference<T> Where(Expression<Func<T, bool>> predicate)
    {
        var compiled = predicate.Compile();
        return new FakeCollectionGroupReference<T>(_firestore, _collectionId, [.. _wherePredicates, compiled], _orderByFields,
            _limit, _startAt, _startAfter, _endAt, _endBefore);
    }

    public ICollectionGroupReference<T> OrderBy<TKey>(Expression<Func<T, TKey>> keySelector)
    {
        var memberName = GetMemberName(keySelector);
        return new FakeCollectionGroupReference<T>(_firestore, _collectionId, _wherePredicates, [.. _orderByFields, (memberName, false)],
            _limit, _startAt, _startAfter, _endAt, _endBefore);
    }

    public ICollectionGroupReference<T> OrderByDescending<TKey>(Expression<Func<T, TKey>> keySelector)
    {
        var memberName = GetMemberName(keySelector);
        return new FakeCollectionGroupReference<T>(_firestore, _collectionId, _wherePredicates, [.. _orderByFields, (memberName, true)],
            _limit, _startAt, _startAfter, _endAt, _endBefore);
    }

    public ICollectionGroupReference<T> OrderByDocumentId()
    {
        return new FakeCollectionGroupReference<T>(_firestore, _collectionId, _wherePredicates, [.. _orderByFields, ("__documentId__", false)],
            _limit, _startAt, _startAfter, _endAt, _endBefore);
    }

    public ICollectionGroupReference<T> Take(int count)
    {
        return new FakeCollectionGroupReference<T>(_firestore, _collectionId, _wherePredicates, _orderByFields,
            count, _startAt, _startAfter, _endAt, _endBefore);
    }

    public Task<Result<IReadOnlyList<DocumentSnapshot<T>>>> GetAsync()
    {
        var hasCursors = _startAt != null || _startAfter != null || _endAt != null || _endBefore != null;
        if (hasCursors && _orderByFields.Count == 0)
        {
            throw new InvalidOperationException(
                "Cursor methods (StartAt, StartAfter, EndAt, EndBefore) require OrderBy to be specified first. " +
                "Firestore cursors are based on field values in the order specified by OrderBy clauses.");
        }

        if (_firestore.TryConsumeSimulatedError(out var error))
            return Task.FromResult(Result<IReadOnlyList<DocumentSnapshot<T>>>.Failure(error!));

        IEnumerable<(string Path, T? Data)> docs = _firestore.GetCollectionGroup<T>(_collectionId);

        foreach (var predicate in _wherePredicates)
        {
            docs = docs.Where(d => d.Data != null && predicate(d.Data));
        }

        var docList = docs.Where(d => d.Data != null).ToList();

        if (_orderByFields.Count > 0)
        {
            docList = ApplyOrdering(docList);
        }

        docList = ApplyCursors(docList);

        if (_limit.HasValue)
        {
            docList = docList.Take(_limit.Value).ToList();
        }

        var snapshots = docList.Select(d => new DocumentSnapshot<T>
        {
            Id = d.Path.Split('/').Last(),
            Path = d.Path,
            Exists = true,
            Data = d.Data,
            Metadata = new SnapshotMetadata { IsFromCache = false, HasPendingWrites = false }
        }).ToList();

        return Task.FromResult(Result<IReadOnlyList<DocumentSnapshot<T>>>.Success(snapshots));
    }

    public Func<ValueTask> OnSnapshot(Action<IReadOnlyList<DocumentSnapshot<T>>> onNext, Action<Exception>? onError = null)
    {
        void Handler(string _) => onNext(GetAsync().Result.Value!);

        _firestore.SubscribeToCollectionGroup(_collectionId, Handler);
        onNext(GetAsync().Result.Value!);

        return () =>
        {
            _firestore.UnsubscribeFromCollectionGroup(_collectionId, Handler);
            return ValueTask.CompletedTask;
        };
    }

    public ICollectionGroupReference<T> StartAt(params object[] fieldValues)
    {
        ArgumentNullException.ThrowIfNull(fieldValues);
        if (fieldValues.Length == 0)
            throw new ArgumentException("At least one field value is required", nameof(fieldValues));

        return new FakeCollectionGroupReference<T>(_firestore, _collectionId, _wherePredicates, _orderByFields,
            _limit, fieldValues, _startAfter, _endAt, _endBefore);
    }

    public ICollectionGroupReference<T> StartAfter(params object[] fieldValues)
    {
        ArgumentNullException.ThrowIfNull(fieldValues);
        if (fieldValues.Length == 0)
            throw new ArgumentException("At least one field value is required", nameof(fieldValues));

        return new FakeCollectionGroupReference<T>(_firestore, _collectionId, _wherePredicates, _orderByFields,
            _limit, _startAt, fieldValues, _endAt, _endBefore);
    }

    public ICollectionGroupReference<T> EndAt(params object[] fieldValues)
    {
        ArgumentNullException.ThrowIfNull(fieldValues);
        if (fieldValues.Length == 0)
            throw new ArgumentException("At least one field value is required", nameof(fieldValues));

        return new FakeCollectionGroupReference<T>(_firestore, _collectionId, _wherePredicates, _orderByFields,
            _limit, _startAt, _startAfter, fieldValues, _endBefore);
    }

    public ICollectionGroupReference<T> EndBefore(params object[] fieldValues)
    {
        ArgumentNullException.ThrowIfNull(fieldValues);
        if (fieldValues.Length == 0)
            throw new ArgumentException("At least one field value is required", nameof(fieldValues));

        return new FakeCollectionGroupReference<T>(_firestore, _collectionId, _wherePredicates, _orderByFields,
            _limit, _startAt, _startAfter, _endAt, fieldValues);
    }

    private List<(string Path, T? Data)> ApplyOrdering(List<(string Path, T? Data)> docs)
    {
        if (_orderByFields.Count == 0)
            return docs;

        IOrderedEnumerable<(string Path, T? Data)>? ordered = null;

        foreach (var (field, descending) in _orderByFields)
        {
            if (string.Equals(field, "__documentId__", StringComparison.Ordinal))
            {
                if (ordered == null)
                {
                    ordered = descending
                        ? docs.OrderByDescending(d => d.Path, StringComparer.Ordinal)
                        : docs.OrderBy(d => d.Path, StringComparer.Ordinal);
                }
                else
                {
                    ordered = descending
                        ? ordered.ThenByDescending(d => d.Path, StringComparer.Ordinal)
                        : ordered.ThenBy(d => d.Path, StringComparer.Ordinal);
                }

                continue;
            }

            var prop = typeof(T).GetProperty(field);
            if (prop == null) continue;

            if (ordered == null)
            {
                ordered = descending
                    ? docs.OrderByDescending(d => prop.GetValue(d.Data))
                    : docs.OrderBy(d => prop.GetValue(d.Data));
            }
            else
            {
                ordered = descending
                    ? ordered.ThenByDescending(d => prop.GetValue(d.Data))
                    : ordered.ThenBy(d => prop.GetValue(d.Data));
            }
        }

        return ordered?.ToList() ?? docs;
    }

    private List<(string Path, T? Data)> ApplyCursors(List<(string Path, T? Data)> docs)
    {
        if (_orderByFields.Count == 0)
            return docs;

        var (orderField, descending) = _orderByFields[0];
        var prop = typeof(T).GetProperty(orderField);
        if (prop == null)
            return docs;

        var result = new List<(string Path, T? Data)>();

        foreach (var doc in docs)
        {
            if (doc.Data == null) continue;

            var value = prop.GetValue(doc.Data);
            var comparable = value as IComparable;

            var passesStartAt = true;
            var passesStartAfter = true;
            var passesEndAt = true;
            var passesEndBefore = true;

            if (_startAt != null && _startAt.Length > 0)
            {
                var cursorValue = _startAt[0] as IComparable;
                if (comparable != null && cursorValue != null)
                {
                    var comparison = comparable.CompareTo(cursorValue);
                    passesStartAt = descending ? comparison <= 0 : comparison >= 0;
                }
            }

            if (_startAfter != null && _startAfter.Length > 0)
            {
                var cursorValue = _startAfter[0] as IComparable;
                if (comparable != null && cursorValue != null)
                {
                    var comparison = comparable.CompareTo(cursorValue);
                    passesStartAfter = descending ? comparison < 0 : comparison > 0;
                }
            }

            if (_endAt != null && _endAt.Length > 0)
            {
                var cursorValue = _endAt[0] as IComparable;
                if (comparable != null && cursorValue != null)
                {
                    var comparison = comparable.CompareTo(cursorValue);
                    passesEndAt = descending ? comparison >= 0 : comparison <= 0;
                }
            }

            if (_endBefore != null && _endBefore.Length > 0)
            {
                var cursorValue = _endBefore[0] as IComparable;
                if (comparable != null && cursorValue != null)
                {
                    var comparison = comparable.CompareTo(cursorValue);
                    passesEndBefore = descending ? comparison > 0 : comparison < 0;
                }
            }

            if (passesStartAt && passesStartAfter && passesEndAt && passesEndBefore)
            {
                result.Add(doc);
            }
        }

        return result;
    }

    private static string GetMemberName<TKey>(Expression<Func<T, TKey>> keySelector)
    {
        if (keySelector.Body is MemberExpression memberExpr)
            return memberExpr.Member.Name;

        throw new ArgumentException("Expression must be a member access expression", nameof(keySelector));
    }
}

internal sealed class FakeDocumentReference<T> : IDocumentReference<T> where T : class
{
    private readonly FakeFirestore _firestore;
    private readonly string _path;

    public FakeDocumentReference(FakeFirestore firestore, string path)
    {
        _firestore = firestore;
        _path = path;
    }

    public string Id => _path.Split('/').Last();
    public string Path => _path;

    public ICollectionReference<TChild> Collection<TChild>(string path) where TChild : class
    {
        return new FakeCollectionReference<TChild>(_firestore, $"{_path}/{path}");
    }

    public Task<Result<DocumentSnapshot<T>>> GetAsync()
    {
        if (_firestore.TryConsumeSimulatedError(out var error))
            return Task.FromResult(Result<DocumentSnapshot<T>>.Failure(error!));

        var data = _firestore.GetDocument<T>(_path);
        var exists = _firestore.DocumentExists(_path);

        return Task.FromResult(Result<DocumentSnapshot<T>>.Success(new DocumentSnapshot<T>
        {
            Id = Id,
            Path = _path,
            Exists = exists,
            Data = data,
            Metadata = new SnapshotMetadata { IsFromCache = false, HasPendingWrites = false }
        }));
    }

    public Task<Result<Unit>> SetAsync(T data, bool merge = false)
    {
        if (_firestore.TryConsumeSimulatedError(out var error))
            return Task.FromResult(Result<Unit>.Failure(error!));

        _firestore.SetDocument(_path, data);
        return Task.FromResult(Result<Unit>.Success(Unit.Value));
    }

    public Task<Result<Unit>> UpdateAsync(object fields)
    {
        if (_firestore.TryConsumeSimulatedError(out var error))
            return Task.FromResult(Result<Unit>.Failure(error!));

        _firestore.UpdateDocument(_path, fields);
        return Task.FromResult(Result<Unit>.Success(Unit.Value));
    }

    public Task<Result<Unit>> DeleteAsync()
    {
        if (_firestore.TryConsumeSimulatedError(out var error))
            return Task.FromResult(Result<Unit>.Failure(error!));

        _firestore.DeleteDocument(_path);
        return Task.FromResult(Result<Unit>.Success(Unit.Value));
    }

    public Func<ValueTask> OnSnapshot(Action<DocumentSnapshot<T>?> onNext, Action<Exception>? onError = null)
    {
        void Handler(string _) => onNext(GetAsync().Result.Value);

        _firestore.SubscribeToDocument(_path, Handler);

        // Emit initial snapshot
        var snapshot = GetAsync().Result.Value;
        onNext(snapshot.Exists ? snapshot : null);

        return () =>
        {
            _firestore.UnsubscribeFromDocument(_path, Handler);
            return ValueTask.CompletedTask;
        };
    }
}

internal sealed class FakeWriteBatch : IWriteBatch
{
    private readonly FakeFirestore _firestore;

    public FakeWriteBatch(FakeFirestore firestore) => _firestore = firestore;

    public IWriteBatch Set<T>(IDocumentReference<T> doc, T data) where T : class
    {
        _firestore.SetDocument(doc.Path, data!);
        return this;
    }

    public IWriteBatch Update<T>(IDocumentReference<T> doc, object fields) where T : class
    {
        _firestore.UpdateDocument(doc.Path, fields);
        return this;
    }

    public IWriteBatch Delete<T>(IDocumentReference<T> doc) where T : class
    {
        _firestore.DeleteDocument(doc.Path);
        return this;
    }
}

internal sealed class FakeTransaction : ITransaction
{
    private readonly FakeFirestore _firestore;

    public FakeTransaction(FakeFirestore firestore) => _firestore = firestore;

    public Task<Result<DocumentSnapshot<T>>> GetAsync<T>(IDocumentReference<T> doc) where T : class
    {
        return doc.GetAsync();
    }

    public ITransaction Set<T>(IDocumentReference<T> doc, T data) where T : class
    {
        _firestore.SetDocument(doc.Path, data!);
        return this;
    }

    public ITransaction Update<T>(IDocumentReference<T> doc, object fields) where T : class
    {
        _firestore.UpdateDocument(doc.Path, fields);
        return this;
    }

    public ITransaction Delete<T>(IDocumentReference<T> doc) where T : class
    {
        _firestore.DeleteDocument(doc.Path);
        return this;
    }
}

internal sealed class FakeAggregateQuery<T> : IAggregateQuery where T : class
{
    private readonly FakeFirestore _firestore;
    private readonly Func<IReadOnlyList<string>> _matchingPaths;

    public FakeAggregateQuery(FakeFirestore firestore, Func<IReadOnlyList<string>> matchingPaths)
    {
        _firestore = firestore;
        _matchingPaths = matchingPaths;
    }

    private List<JsonElement> MatchingDocs() => _firestore.GetDocumentsRaw(_matchingPaths());

    public Task<Result<long>> CountAsync()
    {
        if (_firestore.TryConsumeSimulatedError(out var error))
            return Task.FromResult(Result<long>.Failure(error!));

        var docs = MatchingDocs();
        return Task.FromResult(Result<long>.Success(docs.Count));
    }

    public Task<Result<double>> SumAsync(string field)
    {
        if (_firestore.TryConsumeSimulatedError(out var error))
            return Task.FromResult(Result<double>.Failure(error!));

        var docs = MatchingDocs();
        var fieldName = ToCamelCase(field);

        double sum = 0;
        foreach (var doc in docs)
        {
            if (doc.TryGetProperty(fieldName, out var value) && value.ValueKind == JsonValueKind.Number)
            {
                sum += value.GetDouble();
            }
        }

        return Task.FromResult(Result<double>.Success(sum));
    }

    public Task<Result<double?>> AverageAsync(string field)
    {
        if (_firestore.TryConsumeSimulatedError(out var error))
            return Task.FromResult(Result<double?>.Failure(error!));

        var docs = MatchingDocs();
        if (docs.Count == 0)
            return Task.FromResult(Result<double?>.Success(null));

        var fieldName = ToCamelCase(field);
        double sum = 0;
        int count = 0;

        foreach (var doc in docs)
        {
            if (doc.TryGetProperty(fieldName, out var value) && value.ValueKind == JsonValueKind.Number)
            {
                sum += value.GetDouble();
                count++;
            }
        }

        if (count == 0)
            return Task.FromResult(Result<double?>.Success(null));

        return Task.FromResult(Result<double?>.Success(sum / count));
    }

    private static string ToCamelCase(string name)
    {
        if (string.IsNullOrEmpty(name)) return name;
        return char.ToLowerInvariant(name[0]) + name[1..];
    }
}
