using System.Text.Json;

namespace FireBlazor;

/// <summary>Firebase Authentication service interface.</summary>
public interface IFirebaseAuth
{
    /// <summary>The currently signed-in user, or null if not authenticated.</summary>
    FirebaseUser? CurrentUser { get; }

    /// <summary>Whether a user is currently authenticated.</summary>
    bool IsAuthenticated { get; }

    /// <summary>Event raised when auth state changes.</summary>
    event Action<FirebaseUser?>? OnAuthStateChanged;

    // Email/Password
    Task<Result<FirebaseUser>> SignInWithEmailAsync(string email, string password);
    Task<Result<FirebaseUser>> CreateUserWithEmailAsync(string email, string password);
    Task<Result<Unit>> SendPasswordResetEmailAsync(string email);

    // OAuth Providers
    Task<Result<FirebaseUser>> SignInWithGoogleAsync();
    Task<Result<FirebaseUser>> SignInWithGitHubAsync();
    Task<Result<FirebaseUser>> SignInWithMicrosoftAsync();
    Task<Result<FirebaseUser>> SignInWithAppleAsync();
    Task<Result<FirebaseUser>> SignInWithFacebookAsync();

    // Sign Out
    Task<Result<Unit>> SignOutAsync();

    // ID Token
    Task<Result<string>> GetIdTokenAsync(bool forceRefresh = false);

    // ---------------------------------------------------------------------------------------------
    // Members below were added after the original surface. Each has a default implementation that
    // returns an "auth/operation-not-supported" failure, so implementers written before them keep
    // compiling. The WebAssembly implementation and FakeFirebaseAuth implement all of them.
    // ---------------------------------------------------------------------------------------------

    /// <summary>
    /// Signs in as a new anonymous user (JS SDK <c>signInAnonymously</c>). Anonymous sign-in must be enabled
    /// in the Firebase console. If an anonymous user is already signed in, that user is returned.
    /// </summary>
    Task<Result<FirebaseUser>> SignInAnonymouslyAsync() =>
        Task.FromResult(AuthNotSupported.Failure<FirebaseUser>(nameof(SignInAnonymouslyAsync)));

    /// <summary>
    /// Signs in with a custom token minted by your server with the Firebase Admin SDK
    /// (JS SDK <c>signInWithCustomToken</c>).
    /// </summary>
    /// <param name="customToken">The custom token. Must not be null or empty.</param>
    Task<Result<FirebaseUser>> SignInWithCustomTokenAsync(string customToken) =>
        Task.FromResult(AuthNotSupported.Failure<FirebaseUser>(nameof(SignInWithCustomTokenAsync)));

    /// <summary>
    /// Sends a verification email to the signed-in user (JS SDK <c>sendEmailVerification</c>).
    /// Fails with <c>auth/no-user</c> when nobody is signed in.
    /// </summary>
    /// <param name="continueUrl">Optional URL the action link returns to after verification.</param>
    Task<Result<Unit>> SendEmailVerificationAsync(string? continueUrl = null) =>
        Task.FromResult(AuthNotSupported.Failure<Unit>(nameof(SendEmailVerificationAsync)));

    /// <summary>
    /// Updates the signed-in user's display name and/or photo URL (JS SDK <c>updateProfile</c>).
    /// A <see langword="null"/> argument leaves that field unchanged; an empty string clears it.
    /// Returns the refreshed user and raises <see cref="OnAuthStateChanged"/>.
    /// </summary>
    Task<Result<FirebaseUser>> UpdateProfileAsync(string? displayName = null, string? photoUrl = null) =>
        Task.FromResult(AuthNotSupported.Failure<FirebaseUser>(nameof(UpdateProfileAsync)));

    /// <summary>
    /// Reloads the signed-in user's profile from the server (JS SDK <c>User.reload</c>), for example to pick
    /// up <see cref="FirebaseUser.IsEmailVerified"/> after the user clicked a verification link.
    /// Returns the refreshed user and raises <see cref="OnAuthStateChanged"/>.
    /// </summary>
    Task<Result<FirebaseUser>> ReloadUserAsync() =>
        Task.FromResult(AuthNotSupported.Failure<FirebaseUser>(nameof(ReloadUserAsync)));

    /// <summary>
    /// Returns the decoded ID token for the signed-in user (JS SDK <c>User.getIdTokenResult</c>), including
    /// custom claims set with the Admin SDK. Use <paramref name="forceRefresh"/> after changing claims server-side.
    /// </summary>
    Task<Result<IdTokenResult>> GetIdTokenResultAsync(bool forceRefresh = false) =>
        Task.FromResult(AuthNotSupported.Failure<IdTokenResult>(nameof(GetIdTokenResultAsync)));
}

/// <summary>
/// A decoded Firebase ID token (JS SDK <c>IdTokenResult</c>).
/// </summary>
public sealed class IdTokenResult
{
    /// <summary>The raw ID token (JWT).</summary>
    public required string Token { get; init; }

    /// <summary>When the user last authenticated (signed in or re-authenticated).</summary>
    public DateTimeOffset? AuthTime { get; init; }

    /// <summary>When this token was issued.</summary>
    public DateTimeOffset? IssuedAtTime { get; init; }

    /// <summary>When this token expires.</summary>
    public DateTimeOffset? ExpirationTime { get; init; }

    /// <summary>The sign-in provider used to obtain the token, for example <c>password</c>, <c>google.com</c> or <c>anonymous</c>.</summary>
    public string? SignInProvider { get; init; }

    /// <summary>The second factor used to sign in, for example <c>phone</c> or <c>totp</c>, when multi-factor auth was used.</summary>
    public string? SignInSecondFactor { get; init; }

    /// <summary>
    /// Every claim in the token payload, custom claims included. Values are raw JSON so nested claims survive;
    /// use <see cref="TryGetClaim{T}"/> for typed access.
    /// </summary>
    public IReadOnlyDictionary<string, System.Text.Json.JsonElement> Claims { get; init; } =
        new Dictionary<string, System.Text.Json.JsonElement>();

    /// <summary>Reads a claim as <typeparamref name="T"/>. Returns false when the claim is missing or does not convert.</summary>
    public bool TryGetClaim<T>(string name, out T? value)
    {
        value = default;
        if (!Claims.TryGetValue(name, out var element))
            return false;
        try
        {
            value = element.Deserialize<T>();
            return true;
        }
        catch (System.Text.Json.JsonException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
}

internal static class AuthNotSupported
{
    public const string Code = "auth/operation-not-supported";

    public static Result<T> Failure<T>(string member) =>
        Result<T>.Failure(new FirebaseError(Code, $"{member} is not supported by this IFirebaseAuth implementation."));
}

/// <summary>Represents an authenticated Firebase user.</summary>
public sealed class FirebaseUser
{
    public required string Uid { get; init; }
    public string? Email { get; init; }
    public string? DisplayName { get; init; }
    public string? PhotoUrl { get; init; }
    public bool IsEmailVerified { get; init; }
    public bool IsAnonymous { get; init; }
    public IReadOnlyList<string> Providers { get; init; } = [];
    public DateTimeOffset? CreatedAt { get; init; }
    public DateTimeOffset? LastSignInAt { get; init; }
}

/// <summary>Represents a void/unit result.</summary>
public readonly struct Unit
{
    public static readonly Unit Value = new();
}
