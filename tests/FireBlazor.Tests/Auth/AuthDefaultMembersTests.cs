namespace FireBlazor.Tests.Auth;

/// <summary>
/// An <see cref="IFirebaseAuth"/> implementer written before the newer members existed keeps compiling, and each
/// newer member reports <c>auth/operation-not-supported</c> instead of throwing.
/// </summary>
public class AuthDefaultMembersTests
{
    private readonly IFirebaseAuth _legacy = new LegacyAuth();

    [Fact]
    public async Task Newer_members_fail_with_operation_not_supported()
    {
        var results = new IResultLike[]
        {
            new Wrap<FirebaseUser>(await _legacy.SignInAnonymouslyAsync()),
            new Wrap<FirebaseUser>(await _legacy.SignInWithCustomTokenAsync("t")),
            new Wrap<Unit>(await _legacy.SendEmailVerificationAsync()),
            new Wrap<FirebaseUser>(await _legacy.UpdateProfileAsync("x")),
            new Wrap<FirebaseUser>(await _legacy.ReloadUserAsync()),
            new Wrap<IdTokenResult>(await _legacy.GetIdTokenResultAsync()),
        };

        Assert.All(results, r =>
        {
            Assert.False(r.IsSuccess);
            Assert.Equal("auth/operation-not-supported", r.Code);
        });
    }

    private interface IResultLike
    {
        bool IsSuccess { get; }
        string? Code { get; }
    }

    private sealed class Wrap<T>(Result<T> result) : IResultLike
    {
        public bool IsSuccess => result.IsSuccess;
        public string? Code => result.Error?.Code;
    }

    private sealed class LegacyAuth : IFirebaseAuth
    {
        public FirebaseUser? CurrentUser => null;
        public bool IsAuthenticated => false;
        public event Action<FirebaseUser?>? OnAuthStateChanged { add { } remove { } }
        public Task<Result<FirebaseUser>> SignInWithEmailAsync(string email, string password) => throw new NotSupportedException();
        public Task<Result<FirebaseUser>> CreateUserWithEmailAsync(string email, string password) => throw new NotSupportedException();
        public Task<Result<Unit>> SendPasswordResetEmailAsync(string email) => throw new NotSupportedException();
        public Task<Result<FirebaseUser>> SignInWithGoogleAsync() => throw new NotSupportedException();
        public Task<Result<FirebaseUser>> SignInWithGitHubAsync() => throw new NotSupportedException();
        public Task<Result<FirebaseUser>> SignInWithMicrosoftAsync() => throw new NotSupportedException();
        public Task<Result<FirebaseUser>> SignInWithAppleAsync() => throw new NotSupportedException();
        public Task<Result<FirebaseUser>> SignInWithFacebookAsync() => throw new NotSupportedException();
        public Task<Result<Unit>> SignOutAsync() => throw new NotSupportedException();
        public Task<Result<string>> GetIdTokenAsync(bool forceRefresh = false) => throw new NotSupportedException();
    }
}
