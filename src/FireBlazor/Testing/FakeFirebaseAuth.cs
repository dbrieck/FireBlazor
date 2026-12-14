namespace FireBlazor.Testing;

/// <summary>
/// In-memory fake implementation of IFirebaseAuth for testing.
/// Allows configuring users and simulating auth scenarios.
/// </summary>
/// <remarks>
/// This fake is designed for single-threaded unit tests.
/// It is NOT thread-safe for concurrent access from multiple threads.
/// </remarks>
public sealed class FakeFirebaseAuth : IFirebaseAuth
{
    private readonly Dictionary<string, (string Password, FirebaseUser User)> _users = new();
    private readonly Dictionary<string, FirebaseUser> _oauthProviders = new();
    private FirebaseUser? _currentUser;
    private FirebaseError? _simulatedError;
    private Func<FirebaseUser, string>? _tokenGenerator;
    private readonly Dictionary<string, FirebaseUser> _customTokens = new(StringComparer.Ordinal);
    private readonly Dictionary<string, FirebaseUser> _serverUsers = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyDictionary<string, object?>> _customClaims = new(StringComparer.Ordinal);
    private readonly List<(string Uid, string? ContinueUrl)> _emailVerificationsSent = [];

    /// <summary>Verification emails "sent" by <see cref="SendEmailVerificationAsync"/>, oldest first.</summary>
    public IReadOnlyList<(string Uid, string? ContinueUrl)> EmailVerificationsSent => _emailVerificationsSent;

    public FirebaseUser? CurrentUser => _currentUser;
    public bool IsAuthenticated => _currentUser != null;

    public event Action<FirebaseUser?>? OnAuthStateChanged;

    /// <summary>
    /// Adds a user to the fake auth store.
    /// </summary>
    public void AddUser(string email, string password, FirebaseUser? user = null)
    {
        var firebaseUser = user ?? new FirebaseUser
        {
            Uid = Guid.NewGuid().ToString(),
            Email = email,
            Providers = ["password"]
        };
        _users[email.ToLowerInvariant()] = (password, firebaseUser);
    }

    /// <summary>
    /// Configures an OAuth provider to return a specific user.
    /// </summary>
    public void ConfigureOAuthProvider(string provider, FirebaseUser user)
    {
        _oauthProviders[provider.ToLowerInvariant()] = user;
    }

    /// <summary>
    /// Simulates an error for the next operation.
    /// </summary>
    public void SimulateError(FirebaseError error)
    {
        _simulatedError = error;
    }

    /// <summary>
    /// Configures a custom token generator for testing.
    /// The generator receives the current user and should return a JWT-like token string.
    /// </summary>
    public void ConfigureTokenGenerator(Func<FirebaseUser, string> generator)
    {
        _tokenGenerator = generator;
    }

    /// <summary>
    /// Directly sets the current user (for testing scenarios).
    /// </summary>
    public void SetCurrentUser(FirebaseUser? user)
    {
        _currentUser = user;
        OnAuthStateChanged?.Invoke(_currentUser);
    }

    public Task<Result<FirebaseUser>> SignInWithEmailAsync(string email, string password)
    {
        if (TryConsumeSimulatedError(out var error))
            return Task.FromResult(Result<FirebaseUser>.Failure(error!));

        var key = email.ToLowerInvariant();
        if (!_users.TryGetValue(key, out var stored))
            return Task.FromResult(Result<FirebaseUser>.Failure(new FirebaseError("auth/user-not-found", "User not found")));

        if (stored.Password != password)
            return Task.FromResult(Result<FirebaseUser>.Failure(new FirebaseError("auth/wrong-password", "Wrong password")));

        _currentUser = stored.User;
        OnAuthStateChanged?.Invoke(_currentUser);
        return Task.FromResult(Result<FirebaseUser>.Success(stored.User));
    }

    public Task<Result<FirebaseUser>> CreateUserWithEmailAsync(string email, string password)
    {
        if (TryConsumeSimulatedError(out var error))
            return Task.FromResult(Result<FirebaseUser>.Failure(error!));

        var key = email.ToLowerInvariant();
        if (_users.ContainsKey(key))
            return Task.FromResult(Result<FirebaseUser>.Failure(new FirebaseError("auth/email-already-in-use", "Email already in use")));

        var user = new FirebaseUser
        {
            Uid = Guid.NewGuid().ToString(),
            Email = email,
            Providers = ["password"],
            CreatedAt = DateTimeOffset.UtcNow
        };
        _users[key] = (password, user);
        _currentUser = user;
        OnAuthStateChanged?.Invoke(_currentUser);
        return Task.FromResult(Result<FirebaseUser>.Success(user));
    }

    public Task<Result<Unit>> SendPasswordResetEmailAsync(string email)
    {
        if (TryConsumeSimulatedError(out var error))
            return Task.FromResult(Result<Unit>.Failure(error!));

        // Just succeed - in tests we don't actually send emails
        return Task.FromResult(Result<Unit>.Success(Unit.Value));
    }

    /// <summary>
    /// Makes <see cref="SignInWithCustomTokenAsync"/> sign in <paramref name="user"/> when given <paramref name="customToken"/>.
    /// Any other token fails with <c>auth/invalid-custom-token</c>.
    /// </summary>
    public void ConfigureCustomToken(string customToken, FirebaseUser user)
    {
        _customTokens[customToken] = user;
    }

    /// <summary>
    /// Sets the server-side copy of a user, which <see cref="ReloadUserAsync"/> returns when that user is signed in.
    /// Use it to simulate a change made elsewhere, such as the user clicking an email verification link.
    /// </summary>
    public void SetServerUser(FirebaseUser user)
    {
        _serverUsers[user.Uid] = user;
    }

    /// <summary>
    /// Sets custom claims for a user (like the Admin SDK's <c>setCustomUserClaims</c>), reported by
    /// <see cref="GetIdTokenResultAsync"/>.
    /// </summary>
    public void SetCustomClaims(string uid, IReadOnlyDictionary<string, object?> claims)
    {
        _customClaims[uid] = claims;
    }

    public Task<Result<FirebaseUser>> SignInAnonymouslyAsync()
    {
        if (TryConsumeSimulatedError(out var error))
            return Task.FromResult(Result<FirebaseUser>.Failure(error!));

        // Like the JS SDK: an anonymous user who is already signed in is returned as-is.
        if (_currentUser is { IsAnonymous: true })
            return Task.FromResult(Result<FirebaseUser>.Success(_currentUser));

        var user = new FirebaseUser
        {
            Uid = Guid.NewGuid().ToString(),
            IsAnonymous = true,
            CreatedAt = DateTimeOffset.UtcNow,
            LastSignInAt = DateTimeOffset.UtcNow
        };
        _currentUser = user;
        OnAuthStateChanged?.Invoke(_currentUser);
        return Task.FromResult(Result<FirebaseUser>.Success(user));
    }

    public Task<Result<FirebaseUser>> SignInWithCustomTokenAsync(string customToken)
    {
        if (TryConsumeSimulatedError(out var error))
            return Task.FromResult(Result<FirebaseUser>.Failure(error!));

        if (string.IsNullOrWhiteSpace(customToken) || !_customTokens.TryGetValue(customToken, out var user))
            return Task.FromResult(Result<FirebaseUser>.Failure(new FirebaseError("auth/invalid-custom-token", "The custom token format is incorrect")));

        _currentUser = user;
        OnAuthStateChanged?.Invoke(_currentUser);
        return Task.FromResult(Result<FirebaseUser>.Success(user));
    }

    public Task<Result<Unit>> SendEmailVerificationAsync(string? continueUrl = null)
    {
        if (TryConsumeSimulatedError(out var error))
            return Task.FromResult(Result<Unit>.Failure(error!));

        if (_currentUser == null)
            return Task.FromResult(Result<Unit>.Failure(new FirebaseError("auth/no-user", "No user is currently signed in")));

        _emailVerificationsSent.Add((_currentUser.Uid, continueUrl));
        return Task.FromResult(Result<Unit>.Success(Unit.Value));
    }

    public Task<Result<FirebaseUser>> UpdateProfileAsync(string? displayName = null, string? photoUrl = null)
    {
        if (TryConsumeSimulatedError(out var error))
            return Task.FromResult(Result<FirebaseUser>.Failure(error!));

        if (_currentUser == null)
            return Task.FromResult(Result<FirebaseUser>.Failure(new FirebaseError("auth/no-user", "No user is currently signed in")));

        var current = _currentUser;
        var updated = Copy(current,
            displayName: displayName is null ? current.DisplayName : displayName.Length == 0 ? null : displayName,
            photoUrl: photoUrl is null ? current.PhotoUrl : photoUrl.Length == 0 ? null : photoUrl);
        ReplaceStoredUser(updated);
        _currentUser = updated;
        OnAuthStateChanged?.Invoke(_currentUser);
        return Task.FromResult(Result<FirebaseUser>.Success(updated));
    }

    public Task<Result<FirebaseUser>> ReloadUserAsync()
    {
        if (TryConsumeSimulatedError(out var error))
            return Task.FromResult(Result<FirebaseUser>.Failure(error!));

        if (_currentUser == null)
            return Task.FromResult(Result<FirebaseUser>.Failure(new FirebaseError("auth/no-user", "No user is currently signed in")));

        if (_serverUsers.TryGetValue(_currentUser.Uid, out var server))
        {
            ReplaceStoredUser(server);
            _currentUser = server;
        }

        OnAuthStateChanged?.Invoke(_currentUser);
        return Task.FromResult(Result<FirebaseUser>.Success(_currentUser));
    }

    public Task<Result<IdTokenResult>> GetIdTokenResultAsync(bool forceRefresh = false)
    {
        if (TryConsumeSimulatedError(out var error))
            return Task.FromResult(Result<IdTokenResult>.Failure(error!));

        if (_currentUser == null)
            return Task.FromResult(Result<IdTokenResult>.Failure(new FirebaseError("auth/no-user", "No user is currently signed in")));

        var user = _currentUser;
        var now = DateTimeOffset.UtcNow;
        var provider = user.IsAnonymous ? "anonymous" : user.Providers.FirstOrDefault() ?? "custom";
        var claims = new Dictionary<string, System.Text.Json.JsonElement>(StringComparer.Ordinal)
        {
            ["sub"] = System.Text.Json.JsonSerializer.SerializeToElement(user.Uid),
            ["user_id"] = System.Text.Json.JsonSerializer.SerializeToElement(user.Uid),
            ["email_verified"] = System.Text.Json.JsonSerializer.SerializeToElement(user.IsEmailVerified),
            ["firebase"] = System.Text.Json.JsonSerializer.SerializeToElement(new Dictionary<string, object?> { ["sign_in_provider"] = provider }),
        };
        if (user.Email != null)
            claims["email"] = System.Text.Json.JsonSerializer.SerializeToElement(user.Email);
        if (_customClaims.TryGetValue(user.Uid, out var custom))
        {
            foreach (var (name, value) in custom)
                claims[name] = System.Text.Json.JsonSerializer.SerializeToElement(value);
        }

        return Task.FromResult(Result<IdTokenResult>.Success(new IdTokenResult
        {
            Token = _tokenGenerator?.Invoke(user) ?? GenerateDefaultToken(user),
            AuthTime = user.LastSignInAt ?? now,
            IssuedAtTime = now,
            ExpirationTime = now.AddHours(1),
            SignInProvider = provider,
            Claims = claims
        }));
    }

    private void ReplaceStoredUser(FirebaseUser user)
    {
        foreach (var (key, stored) in _users.ToList())
        {
            if (stored.User.Uid == user.Uid)
                _users[key] = (stored.Password, user);
        }
    }

    private static FirebaseUser Copy(FirebaseUser u, string? displayName, string? photoUrl) => new()
    {
        Uid = u.Uid,
        Email = u.Email,
        DisplayName = displayName,
        PhotoUrl = photoUrl,
        IsEmailVerified = u.IsEmailVerified,
        IsAnonymous = u.IsAnonymous,
        Providers = u.Providers,
        CreatedAt = u.CreatedAt,
        LastSignInAt = u.LastSignInAt
    };

    public Task<Result<FirebaseUser>> SignInWithGoogleAsync() => SignInWithOAuthAsync("google");
    public Task<Result<FirebaseUser>> SignInWithGitHubAsync() => SignInWithOAuthAsync("github");
    public Task<Result<FirebaseUser>> SignInWithMicrosoftAsync() => SignInWithOAuthAsync("microsoft");
    public Task<Result<FirebaseUser>> SignInWithAppleAsync() => SignInWithOAuthAsync("apple");
    public Task<Result<FirebaseUser>> SignInWithFacebookAsync() => SignInWithOAuthAsync("facebook");

    private Task<Result<FirebaseUser>> SignInWithOAuthAsync(string provider)
    {
        if (TryConsumeSimulatedError(out var error))
            return Task.FromResult(Result<FirebaseUser>.Failure(error!));

        if (!_oauthProviders.TryGetValue(provider.ToLowerInvariant(), out var user))
            return Task.FromResult(Result<FirebaseUser>.Failure(new FirebaseError("auth/popup-closed-by-user", "OAuth not configured for testing")));

        _currentUser = user;
        OnAuthStateChanged?.Invoke(_currentUser);
        return Task.FromResult(Result<FirebaseUser>.Success(user));
    }

    public Task<Result<Unit>> SignOutAsync()
    {
        if (TryConsumeSimulatedError(out var error))
            return Task.FromResult(Result<Unit>.Failure(error!));

        _currentUser = null;
        OnAuthStateChanged?.Invoke(_currentUser);
        return Task.FromResult(Result<Unit>.Success(Unit.Value));
    }

    public Task<Result<string>> GetIdTokenAsync(bool forceRefresh = false)
    {
        if (_simulatedError != null)
        {
            var error = _simulatedError;
            _simulatedError = null;
            return Task.FromResult(Result<string>.Failure(error));
        }

        if (_currentUser == null)
            return Task.FromResult(Result<string>.Failure(new FirebaseError("auth/no-user", "No user is currently signed in")));

        var token = _tokenGenerator?.Invoke(_currentUser) ?? GenerateDefaultToken(_currentUser);
        return Task.FromResult(Result<string>.Success(token));
    }

    private static string GenerateDefaultToken(FirebaseUser user)
    {
        // Generate a fake JWT-like token for testing
        // Format: header.payload.signature (base64 encoded)
        var header = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("{\"alg\":\"RS256\",\"typ\":\"JWT\"}"));
        var payload = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(
            System.Text.Json.JsonSerializer.Serialize(new
            {
                sub = user.Uid,
                email = user.Email,
                email_verified = user.IsEmailVerified,
                name = user.DisplayName,
                iat = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                exp = DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds()
            })));
        var signature = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("fake-signature"));
        return $"{header}.{payload}.{signature}";
    }

    /// <summary>
    /// Resets all state.
    /// </summary>
    public void Reset()
    {
        _users.Clear();
        _oauthProviders.Clear();
        _currentUser = null;
        _simulatedError = null;
        _tokenGenerator = null;
        _customTokens.Clear();
        _serverUsers.Clear();
        _customClaims.Clear();
        _emailVerificationsSent.Clear();
    }

    private bool TryConsumeSimulatedError(out FirebaseError? error)
    {
        error = _simulatedError;
        _simulatedError = null;
        return error != null;
    }
}
