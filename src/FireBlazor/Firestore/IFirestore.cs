namespace FireBlazor;

/// <summary>Cloud Firestore service interface.</summary>
public interface IFirestore
{
    ICollectionReference<T> Collection<T>(string path) where T : class;
    ICollectionGroupReference<T> CollectionGroup<T>(string collectionId) where T : class;
    Task<Result<Unit>> BatchAsync(Action<IWriteBatch> operations);
    Task<Result<T>> TransactionAsync<T>(Func<ITransaction, Task<T>> operations);

    /// <summary>
    /// Terminates Firestore, clears the IndexedDB persistent local cache from disk, and
    /// re-initializes Firestore so it remains usable. Call this on sign-out when persistent
    /// local cache is enabled so a prior account's cached data does not survive an in-place
    /// (non-reloaded) account switch.
    /// <para>
    /// Best-effort: if another tab still holds the cache open, the clear may be rejected with a
    /// failed-precondition error. A no-op when persistent local cache was not enabled.
    /// </para>
    /// </summary>
    Task<Result<Unit>> ClearPersistenceAsync();
}

/// <summary>
/// Read-only query surface for Firestore collection-group queries.
/// </summary>
public interface ICollectionGroupReference<T> where T : class
{
    ICollectionGroupReference<T> Where(System.Linq.Expressions.Expression<Func<T, bool>> predicate);
    ICollectionGroupReference<T> OrderBy<TKey>(System.Linq.Expressions.Expression<Func<T, TKey>> keySelector);
    ICollectionGroupReference<T> OrderByDescending<TKey>(System.Linq.Expressions.Expression<Func<T, TKey>> keySelector);
    /// <summary>Deterministic order by Firestore document id (<c>FieldPath.documentId()</c>).</summary>
    ICollectionGroupReference<T> OrderByDocumentId();
    ICollectionGroupReference<T> Take(int count);
    ICollectionGroupReference<T> StartAt(params object[] fieldValues);
    ICollectionGroupReference<T> StartAfter(params object[] fieldValues);

    /// <summary>
    /// Creates a query ending at the provided field values (inclusive). Requires an OrderBy.
    /// The default implementation, used by implementers that predate this member, throws <see cref="NotSupportedException"/>.
    /// </summary>
    ICollectionGroupReference<T> EndAt(params object[] fieldValues) =>
        throw new NotSupportedException($"{GetType().Name} does not implement EndAt for collection-group queries.");

    /// <summary>
    /// Creates a query ending before the provided field values (exclusive). Requires an OrderBy.
    /// The default implementation, used by implementers that predate this member, throws <see cref="NotSupportedException"/>.
    /// </summary>
    ICollectionGroupReference<T> EndBefore(params object[] fieldValues) =>
        throw new NotSupportedException($"{GetType().Name} does not implement EndBefore for collection-group queries.");

    Task<Result<IReadOnlyList<DocumentSnapshot<T>>>> GetAsync();
    Func<ValueTask> OnSnapshot(Action<IReadOnlyList<DocumentSnapshot<T>>> onNext, Action<Exception>? onError = null);
}

public interface ICollectionReference<T> where T : class
{
    ICollectionReference<T> Where(System.Linq.Expressions.Expression<Func<T, bool>> predicate);
    ICollectionReference<T> OrderBy<TKey>(System.Linq.Expressions.Expression<Func<T, TKey>> keySelector);
    ICollectionReference<T> OrderByDescending<TKey>(System.Linq.Expressions.Expression<Func<T, TKey>> keySelector);
    /// <summary>Deterministic order by Firestore document id (<c>FieldPath.documentId()</c>).</summary>
    ICollectionReference<T> OrderByDocumentId();
    ICollectionReference<T> Take(int count);
    ICollectionReference<T> Skip(int count);
    IDocumentReference<T> Document(string id);
    Task<Result<IReadOnlyList<DocumentSnapshot<T>>>> GetAsync();
    Task<Result<DocumentReference>> AddAsync(T data);
    Func<ValueTask> OnSnapshot(Action<IReadOnlyList<DocumentSnapshot<T>>> onNext, Action<Exception>? onError = null);

    /// <summary>
    /// <see cref="OnSnapshot"/> plus the query snapshot's own metadata, so a caller can tell an empty result served from
    /// the local cache (the SDK switched to offline mode before the backend answered) from an empty result the server
    /// confirmed. A per-document <see cref="DocumentSnapshot{T}.Metadata"/> cannot say that for an empty result.
    /// The listener also fires when only the metadata changes (for example cache → server with the same documents).
    /// <para>The metadata argument is <see langword="null"/> when the implementation cannot report it; the default
    /// implementation, used by implementers that predate this member, forwards to <see cref="OnSnapshot"/> and always
    /// passes <see langword="null"/>. Callers must treat <see langword="null"/> as unknown, never as server-confirmed.</para>
    /// </summary>
    Func<ValueTask> OnSnapshotWithMetadata(
        Action<IReadOnlyList<DocumentSnapshot<T>>, SnapshotMetadata?> onNext,
        Action<Exception>? onError = null) =>
        OnSnapshot(docs => onNext(docs, null), onError);

    /// <summary>
    /// Returns an aggregate query for this collection/query.
    /// </summary>
    IAggregateQuery Aggregate();

    /// <summary>
    /// Creates a query starting at the provided field values.
    /// </summary>
    ICollectionReference<T> StartAt(params object[] fieldValues);

    /// <summary>
    /// Creates a query starting after the provided field values.
    /// </summary>
    ICollectionReference<T> StartAfter(params object[] fieldValues);

    /// <summary>
    /// Creates a query ending at the provided field values.
    /// </summary>
    ICollectionReference<T> EndAt(params object[] fieldValues);

    /// <summary>
    /// Creates a query ending before the provided field values.
    /// </summary>
    ICollectionReference<T> EndBefore(params object[] fieldValues);
}

public interface IDocumentReference<T> where T : class
{
    string Id { get; }
    string Path { get; }
    ICollectionReference<TChild> Collection<TChild>(string path) where TChild : class;
    Task<Result<DocumentSnapshot<T>>> GetAsync();
    Task<Result<Unit>> SetAsync(T data, bool merge = false);
    Task<Result<Unit>> UpdateAsync(object fields);
    Task<Result<Unit>> DeleteAsync();
    Func<ValueTask> OnSnapshot(Action<DocumentSnapshot<T>?> onNext, Action<Exception>? onError = null);
}

public sealed class DocumentSnapshot<T> where T : class
{
    public required string Id { get; init; }
    public required string Path { get; init; }
    public required bool Exists { get; init; }
    public T? Data { get; init; }
    public SnapshotMetadata? Metadata { get; init; }
}

public sealed class SnapshotMetadata
{
    public bool IsFromCache { get; init; }
    public bool HasPendingWrites { get; init; }
}

public sealed class DocumentReference
{
    public required string Id { get; init; }
    public required string Path { get; init; }
}

public interface IWriteBatch
{
    IWriteBatch Set<T>(IDocumentReference<T> doc, T data) where T : class;
    IWriteBatch Update<T>(IDocumentReference<T> doc, object fields) where T : class;
    IWriteBatch Delete<T>(IDocumentReference<T> doc) where T : class;
}

public interface ITransaction
{
    Task<Result<DocumentSnapshot<T>>> GetAsync<T>(IDocumentReference<T> doc) where T : class;
    ITransaction Set<T>(IDocumentReference<T> doc, T data) where T : class;
    ITransaction Update<T>(IDocumentReference<T> doc, object fields) where T : class;
    ITransaction Delete<T>(IDocumentReference<T> doc) where T : class;
}

/// <summary>
/// Provides aggregate query operations on a collection.
/// </summary>
public interface IAggregateQuery
{
    /// <summary>
    /// Returns the count of documents matching the query.
    /// </summary>
    Task<Result<long>> CountAsync();

    /// <summary>
    /// Returns the sum of a numeric field across matching documents.
    /// </summary>
    /// <param name="field">The name of the numeric field to sum.</param>
    Task<Result<double>> SumAsync(string field);

    /// <summary>
    /// Returns the average of a numeric field across matching documents.
    /// Returns null if no documents match.
    /// </summary>
    /// <param name="field">The name of the numeric field to average.</param>
    Task<Result<double?>> AverageAsync(string field);
}
