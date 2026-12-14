using System.Text.Json;
using FireBlazor.Platform.Wasm;
using FireBlazor.Testing;
using Microsoft.JSInterop;
using NSubstitute;

namespace FireBlazor.Tests.Firestore;

/// <summary>
/// <see cref="ICollectionGroupReference{T}.EndAt"/> / <see cref="ICollectionGroupReference{T}.EndBefore"/>: collection-group
/// queries get the same upper-bound cursors as collection queries.
/// </summary>
public class CollectionGroupEndCursorTests
{
    public class Comment
    {
        public string? Text { get; set; }
        public int CreatedAt { get; set; }
    }

    [Fact]
    public async Task Wasm_GetAsync_sends_endAt_and_endBefore()
    {
        var (jsInterop, module) = Interop();
        var firestore = new WasmFirestore(jsInterop);

        await firestore.CollectionGroup<Comment>("comments")
            .OrderBy(c => c.CreatedAt)
            .StartAt(10)
            .EndAt(20)
            .GetAsync();

        var queryParams = LastQueryParams(module);
        Assert.Equal("[10]", queryParams.GetProperty("startAt").GetRawText());
        Assert.Equal("[20]", queryParams.GetProperty("endAt").GetRawText());
        Assert.Equal(JsonValueKind.Null, queryParams.GetProperty("endBefore").ValueKind);
    }

    [Fact]
    public async Task Wasm_EndBefore_survives_later_chaining()
    {
        var (jsInterop, module) = Interop();
        var firestore = new WasmFirestore(jsInterop);

        await firestore.CollectionGroup<Comment>("comments")
            .OrderBy(c => c.CreatedAt)
            .EndBefore(20)
            .Where(c => c.Text == "x")
            .Take(5)
            .GetAsync();

        var queryParams = LastQueryParams(module);
        Assert.Equal("[20]", queryParams.GetProperty("endBefore").GetRawText());
        Assert.Equal(5, queryParams.GetProperty("limit").GetInt32());
    }

    [Fact]
    public async Task Wasm_end_cursor_without_OrderBy_throws()
    {
        var (jsInterop, _) = Interop();
        var firestore = new WasmFirestore(jsInterop);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            firestore.CollectionGroup<Comment>("comments").EndAt(20).GetAsync());
    }

    [Fact]
    public void End_cursors_require_a_value()
    {
        var firestore = new WasmFirestore(new FirebaseJsInterop(Substitute.For<IJSRuntime>()));
        var group = firestore.CollectionGroup<Comment>("comments");

        Assert.Throws<ArgumentException>(() => group.EndAt());
        Assert.Throws<ArgumentException>(() => group.EndBefore());
    }

    [Fact]
    public async Task Fake_EndAt_is_inclusive_and_EndBefore_exclusive()
    {
        var firestore = new FakeFirestore();
        foreach (var (parent, createdAt) in new[] { ("p1", 10), ("p2", 20), ("p3", 30) })
        {
            await firestore.Collection<Comment>($"properties/{parent}/comments").AddAsync(new Comment { CreatedAt = createdAt });
        }

        var endAt = await firestore.CollectionGroup<Comment>("comments").OrderBy(c => c.CreatedAt).EndAt(20).GetAsync();
        var endBefore = await firestore.CollectionGroup<Comment>("comments").OrderBy(c => c.CreatedAt).EndBefore(20).GetAsync();

        Assert.Equal([10, 20], endAt.Value.Select(d => d.Data!.CreatedAt));
        Assert.Equal([10], endBefore.Value.Select(d => d.Data!.CreatedAt));
    }

    [Fact]
    public void An_implementer_that_predates_the_members_throws_NotSupported()
    {
        ICollectionGroupReference<Comment> legacy = new LegacyGroup();

        Assert.Throws<NotSupportedException>(() => legacy.EndAt(1));
        Assert.Throws<NotSupportedException>(() => legacy.EndBefore(1));
    }

    private static (FirebaseJsInterop Interop, IJSObjectReference Module) Interop()
    {
        var jsRuntime = Substitute.For<IJSRuntime>();
        var module = Substitute.For<IJSObjectReference>();
        jsRuntime.InvokeAsync<IJSObjectReference>("import", Arg.Any<object?[]?>())
            .Returns(new ValueTask<IJSObjectReference>(module));
        module.InvokeAsync<JsResult<JsonElement>>("firestoreCollectionGroupQuery", Arg.Any<object?[]?>())
            .Returns(new ValueTask<JsResult<JsonElement>>(
                new JsResult<JsonElement> { Success = true, Data = JsonDocument.Parse("[]").RootElement }));
        return (new FirebaseJsInterop(jsRuntime), module);
    }

    private static JsonElement LastQueryParams(IJSObjectReference module)
    {
        var call = module.ReceivedCalls().Last(c =>
            c.GetMethodInfo().Name == nameof(IJSObjectReference.InvokeAsync)
            && Equals(c.GetArguments()[0], "firestoreCollectionGroupQuery"));
        var args = (object?[])call.GetArguments()[1]!;
        return JsonSerializer.SerializeToElement(args[1]);
    }

    private sealed class LegacyGroup : ICollectionGroupReference<Comment>
    {
        public ICollectionGroupReference<Comment> Where(System.Linq.Expressions.Expression<Func<Comment, bool>> predicate) => this;
        public ICollectionGroupReference<Comment> OrderBy<TKey>(System.Linq.Expressions.Expression<Func<Comment, TKey>> keySelector) => this;
        public ICollectionGroupReference<Comment> OrderByDescending<TKey>(System.Linq.Expressions.Expression<Func<Comment, TKey>> keySelector) => this;
        public ICollectionGroupReference<Comment> OrderByDocumentId() => this;
        public ICollectionGroupReference<Comment> Take(int count) => this;
        public ICollectionGroupReference<Comment> StartAt(params object[] fieldValues) => this;
        public ICollectionGroupReference<Comment> StartAfter(params object[] fieldValues) => this;
        public Task<Result<IReadOnlyList<DocumentSnapshot<Comment>>>> GetAsync() => throw new NotSupportedException();
        public Func<ValueTask> OnSnapshot(Action<IReadOnlyList<DocumentSnapshot<Comment>>> onNext, Action<Exception>? onError = null) => throw new NotSupportedException();
    }
}
