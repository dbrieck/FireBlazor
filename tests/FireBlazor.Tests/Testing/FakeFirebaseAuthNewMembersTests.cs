using FireBlazor.Testing;

namespace FireBlazor.Tests.Testing;

public class FakeFirebaseAuthNewMembersTests
{
    private readonly FakeFirebaseAuth _auth = new();

    private static FirebaseUser User(string uid = "u1", bool verified = false, string? name = "Ada", string? photo = null) => new()
    {
        Uid = uid,
        Email = $"{uid}@example.com",
        DisplayName = name,
        PhotoUrl = photo,
        IsEmailVerified = verified,
        Providers = ["password"]
    };

    [Fact]
    public async Task SignInAnonymouslyAsync_creates_an_anonymous_user_once()
    {
        var raised = 0;
        _auth.OnAuthStateChanged += _ => raised++;

        var first = await _auth.SignInAnonymouslyAsync();
        var second = await _auth.SignInAnonymouslyAsync();

        Assert.True(first.Value.IsAnonymous);
        Assert.Null(first.Value.Email);
        Assert.Same(first.Value, second.Value);
        Assert.True(_auth.IsAuthenticated);
        Assert.Equal(1, raised);
    }

    [Fact]
    public async Task SignInWithCustomTokenAsync_signs_in_the_configured_user_only()
    {
        _auth.ConfigureCustomToken("good", User());

        var bad = await _auth.SignInWithCustomTokenAsync("bad");
        Assert.Equal("auth/invalid-custom-token", bad.Error!.Code);
        Assert.Null(_auth.CurrentUser);

        var good = await _auth.SignInWithCustomTokenAsync("good");
        Assert.Equal("u1", good.Value.Uid);
        Assert.Equal("u1", _auth.CurrentUser!.Uid);
    }

    [Fact]
    public async Task SendEmailVerificationAsync_requires_a_user_and_records_the_send()
    {
        Assert.Equal("auth/no-user", (await _auth.SendEmailVerificationAsync()).Error!.Code);

        _auth.SetCurrentUser(User());
        var result = await _auth.SendEmailVerificationAsync("https://app/done");

        Assert.True(result.IsSuccess);
        Assert.Equal(("u1", (string?)"https://app/done"), Assert.Single(_auth.EmailVerificationsSent));
    }

    [Fact]
    public async Task UpdateProfileAsync_null_keeps_a_field_and_empty_clears_it()
    {
        _auth.AddUser("u1@example.com", "pw", User(photo: "https://img/1.png"));
        await _auth.SignInWithEmailAsync("u1@example.com", "pw");

        var renamed = await _auth.UpdateProfileAsync(displayName: "Grace");
        Assert.Equal("Grace", renamed.Value.DisplayName);
        Assert.Equal("https://img/1.png", renamed.Value.PhotoUrl);

        var cleared = await _auth.UpdateProfileAsync(photoUrl: "");
        Assert.Equal("Grace", cleared.Value.DisplayName);
        Assert.Null(cleared.Value.PhotoUrl);
        Assert.Same(cleared.Value, _auth.CurrentUser);

        // The stored account keeps the change across a sign-out and sign-in.
        await _auth.SignOutAsync();
        var again = await _auth.SignInWithEmailAsync("u1@example.com", "pw");
        Assert.Equal("Grace", again.Value.DisplayName);
    }

    [Fact]
    public async Task ReloadUserAsync_picks_up_a_server_side_change()
    {
        _auth.SetCurrentUser(User(verified: false));
        _auth.SetServerUser(User(verified: true));

        Assert.False(_auth.CurrentUser!.IsEmailVerified);
        var reloaded = await _auth.ReloadUserAsync();

        Assert.True(reloaded.Value.IsEmailVerified);
        Assert.True(_auth.CurrentUser!.IsEmailVerified);
    }

    [Fact]
    public async Task ReloadUserAsync_without_a_server_copy_returns_the_current_user()
    {
        Assert.Equal("auth/no-user", (await _auth.ReloadUserAsync()).Error!.Code);

        _auth.SetCurrentUser(User());
        Assert.Equal("u1", (await _auth.ReloadUserAsync()).Value.Uid);
    }

    [Fact]
    public async Task GetIdTokenResultAsync_reports_provider_and_custom_claims()
    {
        _auth.SetCurrentUser(User());
        _auth.SetCustomClaims("u1", new Dictionary<string, object?> { ["admin"] = true, ["workspaces"] = new[] { "WS1" } });

        var result = await _auth.GetIdTokenResultAsync();

        var token = result.Value;
        Assert.False(string.IsNullOrEmpty(token.Token));
        Assert.Equal("password", token.SignInProvider);
        Assert.True(token.ExpirationTime > token.IssuedAtTime);
        Assert.True(token.TryGetClaim<bool>("admin", out var admin) && admin);
        Assert.True(token.TryGetClaim<string[]>("workspaces", out var ws));
        Assert.Equal(["WS1"], ws!);
        Assert.True(token.TryGetClaim<string>("sub", out var sub));
        Assert.Equal("u1", sub);
    }

    [Fact]
    public async Task GetIdTokenResultAsync_for_anonymous_user_reports_anonymous_provider()
    {
        await _auth.SignInAnonymouslyAsync();

        Assert.Equal("anonymous", (await _auth.GetIdTokenResultAsync()).Value.SignInProvider);
    }

    [Fact]
    public async Task Simulated_errors_apply_to_the_new_members()
    {
        _auth.SetCurrentUser(User());
        _auth.SimulateError(new FirebaseError("auth/requires-recent-login", "x"));

        var result = await _auth.UpdateProfileAsync("Grace");

        Assert.Equal("auth/requires-recent-login", result.Error!.Code);
        Assert.Equal("Ada", _auth.CurrentUser!.DisplayName);
    }

    [Fact]
    public async Task Reset_clears_the_new_state()
    {
        _auth.ConfigureCustomToken("t", User());
        _auth.SetCurrentUser(User());
        await _auth.SendEmailVerificationAsync();

        _auth.Reset();

        Assert.Empty(_auth.EmailVerificationsSent);
        Assert.True((await _auth.SignInWithCustomTokenAsync("t")).IsFailure);
    }
}
