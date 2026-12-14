using System.Text.Json;
using FireBlazor.Platform.Wasm;
using Microsoft.JSInterop;
using NSubstitute;

namespace FireBlazor.Tests.Auth;

/// <summary>
/// The Auth members added after the original surface (anonymous and custom-token sign-in, Facebook, email
/// verification, profile update, reload, decoded ID token): each calls its fireblazor.js export and maps the result.
/// </summary>
public class WasmFirebaseAuthNewMembersTests
{
    private static readonly JsUser Ada = new()
    {
        Uid = "u1",
        Email = "ada@example.com",
        DisplayName = "Ada",
        IsEmailVerified = true,
        Providers = ["password"],
        CreatedAt = "Mon, 14 Dec 2026 02:00:00 GMT",
        LastSignInAt = "Mon, 14 Dec 2026 02:30:00 GMT"
    };

    private readonly IJSObjectReference _module = Substitute.For<IJSObjectReference>();
    private readonly WasmFirebaseAuth _auth;

    public WasmFirebaseAuthNewMembersTests()
    {
        var jsRuntime = Substitute.For<IJSRuntime>();
        jsRuntime.InvokeAsync<IJSObjectReference>("import", Arg.Any<object?[]?>())
            .Returns(new ValueTask<IJSObjectReference>(_module));
        _auth = new WasmFirebaseAuth(new FirebaseJsInterop(jsRuntime));
    }

    private void ReturnsUser(string function, JsUser? user = null) =>
        _module.InvokeAsync<JsResult<JsUser>>(function, Arg.Any<object?[]?>())
            .Returns(new ValueTask<JsResult<JsUser>>(new JsResult<JsUser> { Success = true, Data = user ?? Ada }));

    private void Fails<T>(string function, string code) =>
        _module.InvokeAsync<JsResult<T>>(function, Arg.Any<object?[]?>())
            .Returns(new ValueTask<JsResult<T>>(new JsResult<T> { Success = false, Error = new JsError { Code = code, Message = code } }));

    private object?[] ArgsOf(string function)
    {
        var call = _module.ReceivedCalls().Last(c =>
            c.GetMethodInfo().Name == nameof(IJSObjectReference.InvokeAsync) && Equals(c.GetArguments()[0], function));
        return (object?[])call.GetArguments()[1]!;
    }

    public static TheoryData<string, Func<IFirebaseAuth, Task<Result<FirebaseUser>>>> SignInCalls => new()
    {
        { "signInWithFacebook", a => a.SignInWithFacebookAsync() },
        { "signInAnonymously", a => a.SignInAnonymouslyAsync() },
        { "signInWithCustomToken", a => a.SignInWithCustomTokenAsync("tok") },
        { "updateProfile", a => a.UpdateProfileAsync("Ada", null) },
        { "reloadUser", a => a.ReloadUserAsync() },
    };

    [Theory]
    [MemberData(nameof(SignInCalls))]
    public async Task User_returning_calls_map_the_user_set_CurrentUser_and_raise_the_event(
        string function, Func<IFirebaseAuth, Task<Result<FirebaseUser>>> act)
    {
        ReturnsUser(function);
        FirebaseUser? raised = null;
        _auth.OnAuthStateChanged += u => raised = u;

        var result = await act(_auth);

        Assert.True(result.IsSuccess);
        Assert.Equal("u1", result.Value.Uid);
        Assert.True(result.Value.IsEmailVerified);
        Assert.Equal(new DateTimeOffset(2026, 12, 14, 2, 30, 0, TimeSpan.Zero), result.Value.LastSignInAt);
        Assert.Same(result.Value, _auth.CurrentUser);
        Assert.Same(result.Value, raised);
    }

    [Theory]
    [MemberData(nameof(SignInCalls))]
    public async Task User_returning_calls_pass_JS_errors_through(
        string function, Func<IFirebaseAuth, Task<Result<FirebaseUser>>> act)
    {
        Fails<JsUser>(function, "auth/no-user");

        var result = await act(_auth);

        Assert.True(result.IsFailure);
        Assert.Equal("auth/no-user", result.Error!.Code);
        Assert.Null(_auth.CurrentUser);
    }

    [Fact]
    public async Task SignInWithFacebookAsync_no_longer_throws()
    {
        ReturnsUser("signInWithFacebook");

        var result = await _auth.SignInWithFacebookAsync();

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task SignInWithCustomTokenAsync_passes_the_token_and_rejects_a_blank_one_without_calling_JS()
    {
        ReturnsUser("signInWithCustomToken");

        await _auth.SignInWithCustomTokenAsync("tok-123");
        Assert.Equal(["tok-123"], ArgsOf("signInWithCustomToken"));

        var blank = await _auth.SignInWithCustomTokenAsync("  ");
        Assert.Equal("auth/invalid-custom-token", blank.Error!.Code);
        Assert.Single(_module.ReceivedCalls(), c => Equals(c.GetArguments()[0], "signInWithCustomToken"));
    }

    [Fact]
    public async Task UpdateProfileAsync_passes_null_for_unchanged_and_empty_for_cleared()
    {
        ReturnsUser("updateProfile");

        await _auth.UpdateProfileAsync(photoUrl: "");

        Assert.Equal([null, ""], ArgsOf("updateProfile"));
    }

    [Fact]
    public async Task SendEmailVerificationAsync_passes_the_continue_url_and_maps_errors()
    {
        _module.InvokeAsync<JsResult<object>>("sendEmailVerification", Arg.Any<object?[]?>())
            .Returns(new ValueTask<JsResult<object>>(new JsResult<object> { Success = true }));

        var ok = await _auth.SendEmailVerificationAsync("https://app.example.com/done");
        Assert.True(ok.IsSuccess);
        Assert.Equal(["https://app.example.com/done"], ArgsOf("sendEmailVerification"));

        Fails<object>("sendEmailVerification", "auth/too-many-requests");
        var failed = await _auth.SendEmailVerificationAsync();
        Assert.Equal("auth/too-many-requests", failed.Error!.Code);
    }

    [Fact]
    public async Task GetIdTokenResultAsync_maps_times_provider_and_claims()
    {
        var claims = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>("""{"admin":true,"roles":["owner","viewer"],"tier":3}""")!;
        _module.InvokeAsync<JsResult<JsIdTokenResult>>("getIdTokenResult", Arg.Any<object?[]?>())
            .Returns(new ValueTask<JsResult<JsIdTokenResult>>(new JsResult<JsIdTokenResult>
            {
                Success = true,
                Data = new JsIdTokenResult
                {
                    Token = "jwt",
                    AuthTime = "Mon, 14 Dec 2026 02:30:00 GMT",
                    IssuedAtTime = "Mon, 14 Dec 2026 02:31:00 GMT",
                    ExpirationTime = "Mon, 14 Dec 2026 03:31:00 GMT",
                    SignInProvider = "password",
                    Claims = claims
                }
            }));

        var result = await _auth.GetIdTokenResultAsync(forceRefresh: true);

        Assert.Equal([true], ArgsOf("getIdTokenResult"));
        var token = result.Value;
        Assert.Equal("jwt", token.Token);
        Assert.Equal("password", token.SignInProvider);
        Assert.Equal(new DateTimeOffset(2026, 12, 14, 3, 31, 0, TimeSpan.Zero), token.ExpirationTime);
        Assert.True(token.TryGetClaim<bool>("admin", out var admin) && admin);
        Assert.True(token.TryGetClaim<string[]>("roles", out var roles));
        Assert.Equal(["owner", "viewer"], roles!);
        Assert.True(token.TryGetClaim<int>("tier", out var tier) && tier == 3);
        Assert.False(token.TryGetClaim<int>("roles", out _));
        Assert.False(token.TryGetClaim<string>("missing", out _));
    }

    [Fact]
    public async Task GetIdTokenResultAsync_maps_errors()
    {
        Fails<JsIdTokenResult>("getIdTokenResult", "auth/no-user");

        var result = await _auth.GetIdTokenResultAsync();

        Assert.Equal("auth/no-user", result.Error!.Code);
    }
}
