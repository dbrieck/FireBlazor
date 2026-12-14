using FireBlazor.Testing;

namespace FireBlazor.Tests.Docs;

/// <summary>
/// The README's newer C# samples, copied here so a rename or signature change breaks the build instead of the docs.
/// They run against <see cref="FakeFirebase"/> where the fakes support them. Keep them in step with README.md.
/// </summary>
public class ReadmeSnippetTests
{
    private readonly FakeFirebase _fake = new();
    private IFirebase Firebase => _fake;

    public class CalendarEvent
    {
        public string? StartDate { get; set; }
    }

    public class TodoItem
    {
        public long CreatedAt { get; set; }
    }

    public class Comment
    {
        public string? AuthorId { get; set; }
        public long CreatedAt { get; set; }
    }

    public class Order
    {
        public string? Status { get; set; }
    }

    [Fact]
    public async Task Authentication_and_account_management()
    {
        var customToken = "server-minted";
        _fake.FakeAuth.ConfigureCustomToken(customToken, new FirebaseUser { Uid = "u1", Email = "ada@example.com", Providers = ["password"] });
        _fake.FakeAuth.SetCustomClaims("u1", new Dictionary<string, object?> { ["admin"] = true });

        var anonymous = await Firebase.Auth.SignInAnonymouslyAsync();
        Assert.True(anonymous.Value.IsAnonymous);
        var result = await Firebase.Auth.SignInWithCustomTokenAsync(customToken);
        Assert.True(result.IsSuccess);

        // Account Management
        await Firebase.Auth.SendEmailVerificationAsync(continueUrl: "https://your-app.example.com/verified");
        var reloaded = await Firebase.Auth.ReloadUserAsync();
        bool verified = reloaded.IsSuccess && reloaded.Value.IsEmailVerified;
        Assert.False(verified);

        await Firebase.Auth.UpdateProfileAsync(displayName: "Ada Lovelace");
        await Firebase.Auth.UpdateProfileAsync(photoUrl: "");
        Assert.Equal("Ada Lovelace", Firebase.Auth.CurrentUser!.DisplayName);

        // Custom Claims
        var tokenResult = await Firebase.Auth.GetIdTokenResultAsync(forceRefresh: true);
        var showAdmin = tokenResult.IsSuccess && tokenResult.Value.TryGetClaim<bool>("admin", out var isAdmin) && isAdmin;
        Assert.True(showAdmin);
    }

    [Fact]
    public async Task Range_queries_collection_groups_and_aggregates()
    {
        var january = await Firebase.Firestore
            .Collection<CalendarEvent>("events")
            .OrderBy(e => e.StartDate)
            .StartAt("2026-01-01")
            .EndAt("2026-01-31")
            .GetAsync();
        Assert.True(january.IsSuccess);

        long lastCreatedAt = 0;
        var nextPage = await Firebase.Firestore
            .Collection<TodoItem>("todos")
            .OrderBy(t => t.CreatedAt)
            .StartAfter(lastCreatedAt)
            .Take(20)
            .GetAsync();
        Assert.True(nextPage.IsSuccess);

        var userId = "u1";
        long cutoff = 100;
        var recent = await Firebase.Firestore
            .CollectionGroup<Comment>("comments")
            .Where(c => c.AuthorId == userId)
            .OrderByDescending(c => c.CreatedAt)
            .EndBefore(cutoff)
            .Take(25)
            .GetAsync();
        Assert.True(recent.IsSuccess);

        var openCount = await Firebase.Firestore.Collection<Order>("orders")
            .Where(o => o.Status == "open")
            .Aggregate()
            .CountAsync();
        Assert.Equal(0, openCount.Value);
    }

    [Fact]
    public void Function_calling_config_builds()
    {
        var config = new GenerationConfig
        {
            Tools =
            [
                Tool.WithFunctions(new FunctionDeclaration
                {
                    Name = "get_weather",
                    Description = "Get weather for a location",
                    Parameters = new FunctionParameters
                    {
                        Properties = new Dictionary<string, ParameterSchema>
                        {
                            ["location"] = new() { Type = "string", Description = "City name" }
                        },
                        Required = ["location"]
                    }
                })
            ]
        };

        var model = Firebase.AI.GetModel("gemini-2.5-flash", config);
        Assert.NotNull(model);
        Assert.Equal("get_weather", config.Tools![0].FunctionDeclarations![0].Name);
    }
}
