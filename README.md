# FireBlazor

**Firebase for Blazor - Zero boilerplate, delightful DX**

A comprehensive, type-safe Firebase SDK for Blazor WebAssembly applications. FireBlazor provides first-class .NET integration with Firebase services including Authentication, Cloud Firestore, Cloud Storage, Realtime Database, App Check, and Firebase AI Logic (Gemini).

[![.NET 10.0](https://img.shields.io/badge/.NET-10.0-512BD4)](https://dotnet.microsoft.com/)
[![NuGet](https://img.shields.io/nuget/v/FireBlazor.svg)](https://www.nuget.org/packages/FireBlazor)
[![NuGet Downloads](https://img.shields.io/nuget/dt/FireBlazor.svg)](https://www.nuget.org/packages/FireBlazor)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](https://opensource.org/licenses/MIT)
[![GitHub stars](https://img.shields.io/github/stars/mashrulhaque/FireBlazor?style=social)](https://github.com/mashrulhaque/FireBlazor)

**[Documentation](https://mashrulhaque.github.io/FireBlazor/)** | **[Getting Started](https://mashrulhaque.github.io/FireBlazor/getting-started.html)** | **[API Reference](https://mashrulhaque.github.io/FireBlazor/)**

---

## Why FireBlazor?

Looking for a **Firebase SDK for Blazor** or a **.NET Firebase alternative**? The official Firebase JavaScript SDK doesn't integrate well with Blazor's component model. FireBlazor solves this with:

| FireBlazor | JS SDK via Interop |
|------------|-------------------|
| Native C# types | Manual JS interop |
| LINQ-style queries | String-based queries |
| `Result<T>` error handling | Try-catch exceptions |
| Blazor authorization integration | Manual auth state |
| IntelliSense & compile-time safety | Runtime errors |
| Full emulator support | Complex setup |

**Perfect for:** Blazor WebAssembly apps needing Firebase Authentication, Firestore, Storage, Realtime Database, or Gemini AI.

---

## Demo

<!-- TODO: Add screenshot or GIF of sample app -->
<!-- ![FireBlazor Demo](docs/images/demo.gif) -->

Check out the [sample application](samples/FireBlazor.Sample.Wasm) to see FireBlazor in action.

---

## Features

- **Firebase Authentication** - Email/password, anonymous, custom tokens, Google, GitHub, Microsoft, Apple and Facebook; email verification, profile updates and decoded ID tokens with custom claims
- **Cloud Firestore** - LINQ-style queries, real-time subscriptions, transactions, batch operations
- **Cloud Storage** - File upload/download with progress tracking, metadata management
- **Realtime Database** - Real-time synchronization, presence detection, offline support
- **App Check** - reCAPTCHA v3/Enterprise integration for backend protection
- **Firebase AI Logic** - Gemini model integration with streaming, function calling, and grounding
- **Result Pattern** - Functional error handling without exceptions
- **Blazor Authorization** - Seamless integration with `[Authorize]` and `<AuthorizeView>`
- **Emulator Support** - Full local development with Firebase Emulator Suite
- **Testing Infrastructure** - Complete fake implementations for unit testing

## Installation

```bash
dotnet add package FireBlazor
```

## Getting Started

### 1. Configure Services

```csharp
// Program.cs
var builder = WebAssemblyHostBuilder.CreateDefault(args);

builder.Services.AddFirebase(options => options
    .WithProject("your-project-id")
    .WithApiKey("your-api-key")
    .WithAuthDomain("your-project.firebaseapp.com")
    .WithStorageBucket("your-project.firebasestorage.app")
    .WithDatabaseUrl("https://your-project.firebasedatabase.app")
    .UseAuth(auth => auth
        .EnableEmailPassword()
        .EnableGoogle("google-client-id"))
    .UseFirestore()
    .UseStorage()
    .UseRealtimeDatabase()
    .UseAppCheck(appCheck => appCheck
        .ReCaptchaV3("your-recaptcha-site-key")));

// Optional: Enable Blazor authorization
builder.Services.AddFirebaseAuthorization(options =>
{
    options.LoginPath = "/login";
    options.AccessDeniedPath = "/access-denied";
});
```

### 2. Initialize Firebase

```razor
@inject IFirebase Firebase

@code {
    protected override async Task OnInitializedAsync()
    {
        await Firebase.InitializeAsync();
    }
}
```

### 3. Use Firebase Services

```razor
@inject IFirebase Firebase

<h3>Welcome, @_user?.DisplayName</h3>

@code {
    private FirebaseUser? _user;

    protected override void OnInitialized()
    {
        _user = Firebase.Auth.CurrentUser;
        Firebase.Auth.OnAuthStateChanged += user =>
        {
            _user = user;
            InvokeAsync(StateHasChanged);
        };
    }
}
```

## Authentication

FireBlazor supports multiple authentication providers:

```csharp
// Email/Password
var result = await Firebase.Auth.SignInWithEmailAsync("user@example.com", "password");
var result = await Firebase.Auth.CreateUserWithEmailAsync("user@example.com", "password");

// OAuth Providers (popup)
var result = await Firebase.Auth.SignInWithGoogleAsync();
var result = await Firebase.Auth.SignInWithGitHubAsync();
var result = await Firebase.Auth.SignInWithMicrosoftAsync();
var result = await Firebase.Auth.SignInWithAppleAsync();
var result = await Firebase.Auth.SignInWithFacebookAsync();

// Anonymous (enable it under Authentication > Sign-in method)
var result = await Firebase.Auth.SignInAnonymouslyAsync();

// Custom token minted by your server with the Firebase Admin SDK
var result = await Firebase.Auth.SignInWithCustomTokenAsync(customToken);

// Sign Out
await Firebase.Auth.SignOutAsync();

// Get ID Token
var tokenResult = await Firebase.Auth.GetIdTokenAsync(forceRefresh: true);
```

### Account Management

```csharp
// Send a verification email, then pick up the verified flag once the user clicks the link
await Firebase.Auth.SendEmailVerificationAsync(continueUrl: "https://your-app.example.com/verified");
var reloaded = await Firebase.Auth.ReloadUserAsync();
bool verified = reloaded.IsSuccess && reloaded.Value.IsEmailVerified;

// Update the profile: null leaves a field unchanged, "" clears it
await Firebase.Auth.UpdateProfileAsync(displayName: "Ada Lovelace");
await Firebase.Auth.UpdateProfileAsync(photoUrl: "");
```

### Custom Claims

```csharp
// forceRefresh after your server changed the user's claims
var tokenResult = await Firebase.Auth.GetIdTokenResultAsync(forceRefresh: true);
if (tokenResult.IsSuccess && tokenResult.Value.TryGetClaim<bool>("admin", out var isAdmin) && isAdmin)
{
    // show admin UI
}
// tokenResult.Value.SignInProvider, .ExpirationTime, .AuthTime, .Claims
```

### User Properties

```csharp
FirebaseUser user = Firebase.Auth.CurrentUser;
// user.Uid, user.Email, user.DisplayName, user.PhotoUrl
// user.IsEmailVerified, user.IsAnonymous, user.Providers
// user.CreatedAt, user.LastSignInAt
```

## Cloud Firestore

### CRUD Operations

```csharp
// Create
var result = await Firebase.Firestore
    .Collection<TodoItem>("todos")
    .AddAsync(new TodoItem { Title = "Buy groceries", Completed = false });

// Read
var result = await Firebase.Firestore
    .Collection<TodoItem>("todos")
    .Where(t => t.Completed == false)
    .OrderBy(t => t.CreatedAt)
    .Take(10)
    .GetAsync();

// Update
var result = await Firebase.Firestore
    .Collection<TodoItem>("todos")
    .Document("doc-id")
    .UpdateAsync(new { Completed = true });

// Delete
var result = await Firebase.Firestore
    .Collection<TodoItem>("todos")
    .Document("doc-id")
    .DeleteAsync();
```

### Range Queries and Cursors

```csharp
// Cursors need an OrderBy; values line up with the OrderBy fields
var january = await Firebase.Firestore
    .Collection<CalendarEvent>("events")
    .OrderBy(e => e.StartDate)
    .StartAt("2026-01-01")
    .EndAt("2026-01-31")
    .GetAsync();

// Next page after the last document you showed
var nextPage = await Firebase.Firestore
    .Collection<TodoItem>("todos")
    .OrderBy(t => t.CreatedAt)
    .StartAfter(lastCreatedAt)
    .Take(20)
    .GetAsync();
```

`Skip()` is not supported on WebAssembly (Firestore has no offset queries); use `StartAfter`.

### Collection Group Queries

```csharp
// Every "comments" subcollection, whatever its parent document
var recent = await Firebase.Firestore
    .CollectionGroup<Comment>("comments")
    .Where(c => c.AuthorId == userId)
    .OrderByDescending(c => c.CreatedAt)
    .EndBefore(cutoff)
    .Take(25)
    .GetAsync();
```

### Real-time Subscriptions

```csharp
var unsubscribe = Firebase.Firestore
    .Collection<TodoItem>("todos")
    .Where(t => t.UserId == currentUserId)
    .OnSnapshot(
        snapshot => {
            _items = snapshot.ToList();
            InvokeAsync(StateHasChanged);
        },
        error => Console.WriteLine(error.Message));

// Later: await unsubscribe();
```

Listeners honor the whole query, cursors included, so `OnSnapshot` delivers the same documents as
`GetAsync` would. To tell a result served from the offline cache from one the server confirmed, use
`OnSnapshotWithMetadata((docs, metadata) => ...)` and check `metadata?.IsFromCache`.

### Transactions & Batch Operations

```csharp
// Transaction
var result = await Firebase.Firestore.TransactionAsync<string>(async tx =>
{
    var fromDoc = Firebase.Firestore.Collection<Account>("accounts").Document("from");
    var toDoc = Firebase.Firestore.Collection<Account>("accounts").Document("to");

    var fromSnap = await tx.GetAsync(fromDoc);
    var toSnap = await tx.GetAsync(toDoc);

    tx.Update(fromDoc, new { Balance = fromSnap.Value.Data.Balance - 100 });
    tx.Update(toDoc, new { Balance = toSnap.Value.Data.Balance + 100 });

    return "Transfer complete";
});

// Batch
var result = await Firebase.Firestore.BatchAsync(batch =>
{
    batch.Set(collection.Document("doc1"), item1);
    batch.Update(collection.Document("doc2"), new { Status = "updated" });
    batch.Delete(collection.Document("doc3"));
});
```

### Field Values

```csharp
// Server timestamp
await docRef.UpdateAsync(new { UpdatedAt = FieldValue.ServerTimestamp() });

// Atomic increment
await docRef.UpdateAsync(new { ViewCount = FieldValue.Increment(1) });

// Array operations
await docRef.UpdateAsync(new { Tags = FieldValue.ArrayUnion("new-tag") });
await docRef.UpdateAsync(new { Tags = FieldValue.ArrayRemove("old-tag") });
```

### Aggregate Queries

```csharp
var count = await Firebase.Firestore.Collection<Item>("items").Aggregate().CountAsync();
var total = await Firebase.Firestore.Collection<Order>("orders").Aggregate().SumAsync("amount");
var avg = await Firebase.Firestore.Collection<Product>("products").Aggregate().AverageAsync("price");

// Aggregates run over the whole query: where, order, cursors and limit
var openCount = await Firebase.Firestore.Collection<Order>("orders")
    .Where(o => o.Status == "open")
    .Aggregate()
    .CountAsync();
```

Note that an `OrderBy` also filters: Firestore leaves out documents that lack the ordered field, in
aggregates as in reads.

### Offline Persistence (IndexedDB Cache)

By default Firestore uses an in-memory cache, so cached documents are lost on a full page
reload or cold app start. Opt into the IndexedDB-backed **persistent local cache** so cached
data survives reloads and cold starts — re-subscriptions then paint warm data from cache before
the network read completes, and reads keep working while offline.

```csharp
builder.Services.AddFirebase(options => options
    .WithProject("your-project-id")
    // Persistent, multi-tab cache (persistentLocalCache + persistentMultipleTabManager)
    .UseFirestore(fs => fs.UsePersistentLocalCache()));

// Single-tab cache with a custom size limit:
//   .UseFirestore(fs => fs.UsePersistentLocalCache(multiTab: false, cacheSizeBytes: 50 * 1024 * 1024));
```

Because the cache lives on disk, a prior account's data would otherwise survive an in-place
(non-reloaded) sign-out. When persistent local cache is enabled, FireBlazor **clears the cache
automatically on sign-out** (`terminate` + `clearIndexedDbPersistence`, then re-initializes
Firestore so it stays usable). You can also clear it explicitly:

```csharp
await Firebase.Firestore.ClearPersistenceAsync();
```

> **Multi-tab note:** clearing IndexedDB requires that no other tab holds the cache open. If
> another tab is active, the clear is rejected (`failed-precondition`) and reported via the
> returned `Result`; sign-out itself still succeeds. Persistent cache is skipped automatically
> when a Firestore emulator is configured.

## Cloud Storage

### Upload Files

```csharp
// Upload with progress
var result = await Firebase.Storage
    .Ref($"uploads/{Guid.NewGuid()}/{file.Name}")
    .PutAsync(
        browserFile,
        new StorageMetadata { ContentType = file.ContentType },
        progress => {
            _uploadProgress = progress.Percentage;
            InvokeAsync(StateHasChanged);
        });

// Upload string content
await Firebase.Storage
    .Ref("data/config.json")
    .PutStringAsync(jsonContent, StringFormat.Raw, new StorageMetadata { ContentType = "application/json" });
```

### Download Files

```csharp
// Get download URL
var urlResult = await Firebase.Storage.Ref("path/to/file.png").GetDownloadUrlAsync();

// Download as bytes
var bytesResult = await Firebase.Storage.Ref("path/to/file.png").GetBytesAsync(maxSize: 10_000_000);

// Download as stream
var streamResult = await Firebase.Storage.Ref("path/to/file.png").GetStreamAsync();
```

### Manage Files

```csharp
// Get metadata
var metadata = await Firebase.Storage.Ref("path/to/file").GetMetadataAsync();

// Update metadata
await Firebase.Storage.Ref("path/to/file").UpdateMetadataAsync(new StorageMetadata
{
    CacheControl = "public, max-age=3600",
    CustomMetadata = new Dictionary<string, string> { ["version"] = "1.0" }
});

// Delete
await Firebase.Storage.Ref("path/to/file").DeleteAsync();

// List files
var listResult = await Firebase.Storage.Ref("uploads").ListAllAsync();
```

## Realtime Database

### Basic Operations

```csharp
// Set data
await Firebase.RealtimeDb.Ref("users/user1").SetAsync(userData);

// Push data (auto-generated key)
var pushResult = await Firebase.RealtimeDb.Ref("messages").PushAsync(message);

// Get data
var result = await Firebase.RealtimeDb.Ref("users/user1").GetAsync<User>();

// Update data
await Firebase.RealtimeDb.Ref("users/user1").UpdateAsync(new { Status = "online" });

// Remove data
await Firebase.RealtimeDb.Ref("users/user1").RemoveAsync();
```

### Real-time Listeners

```csharp
var unsubscribe = Firebase.RealtimeDb
    .Ref("messages")
    .OrderByChild("timestamp")
    .LimitToLast(50)
    .OnValue<Dictionary<string, Message>>(
        snapshot => {
            if (snapshot.Exists)
                _messages = snapshot.Value.Values.ToList();
            InvokeAsync(StateHasChanged);
        },
        error => Console.WriteLine(error.Message));
```

### Server Values & Transactions

```csharp
// Server timestamp
await Firebase.RealtimeDb.Ref("posts/post1").UpdateAsync(new {
    CreatedAt = ServerValue.Timestamp
});

// Atomic increment
await Firebase.RealtimeDb.Ref("counters/visits").SetAsync(ServerValue.Increment(1));

// Transaction
var result = await Firebase.RealtimeDb
    .Ref("likes/post1")
    .TransactionAsync<int>(current => (current ?? 0) + 1);
```

### Presence Detection

```csharp
// Set online status
await Firebase.RealtimeDb.Ref($"presence/{userId}").SetAsync(new { Status = "online" });

// Set offline status on disconnect
await Firebase.RealtimeDb
    .Ref($"presence/{userId}")
    .OnDisconnect()
    .SetAsync(new { Status = "offline", LastSeen = ServerValue.Timestamp });
```

## Firebase AI Logic (Gemini)

### Text Generation

```csharp
var model = Firebase.AI.GetModel("gemini-2.5-flash", new GenerationConfig
{
    SystemInstruction = "You are a helpful assistant.",
    Temperature = 0.7f,
    MaxOutputTokens = 1024
});

var result = await model.GenerateContentAsync("Explain quantum computing in simple terms.");
Console.WriteLine(result.Value.Text);
```

### Streaming Responses

```csharp
await foreach (var chunk in model.GenerateContentStreamAsync("Write a story about a robot."))
{
    if (chunk.IsSuccess && !chunk.Value.IsFinal)
    {
        _response += chunk.Value.Text;
        StateHasChanged();
    }
}
```

### Multi-turn Chat

```csharp
var chat = model.StartChat(new ChatOptions
{
    History = previousMessages
});

var response = await chat.SendMessageAsync("What's the weather like?");

// Streaming chat
await foreach (var chunk in chat.SendMessageStreamAsync("Tell me more."))
{
    _response += chunk.Value.Text;
    StateHasChanged();
}
```

### Multimodal Input

```csharp
var parts = new List<ContentPart>
{
    ContentPart.Text("What's in this image?"),
    ContentPart.Image(imageBytes, "image/png")
};

var result = await model.GenerateContentAsync(parts);
```

### Function Calling

```csharp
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
var result = await model.GenerateContentAsync("What's the weather in Tokyo?");

if (result.Value.HasFunctionCalls)
{
    foreach (var call in result.Value.FunctionCalls)
    {
        var location = call.GetArgument<string>("location");
        // Run the function, then send its result back in the conversation
    }
}
```

`FunctionRegistry` can build declarations from methods marked `[AIFunction]` and execute calls for you:
`registry.RegisterInstance(service)`, `registry.GetDeclarations()`, `await registry.ExecuteAsync(call)`.

### Grounding with Google Search

```csharp
var config = new GenerationConfig
{
    Grounding = GroundingConfig.WithGoogleSearch()
};

var model = Firebase.AI.GetModel("gemini-2.5-flash", config);
var result = await model.GenerateContentAsync("What are the latest news about AI?");

if (result.Value.IsGrounded)
{
    // Response includes web search results
}
```

### Image Generation

```csharp
var imageModel = Firebase.AI.GetImageModel("imagen-4.0-generate-001");
var result = await imageModel.GenerateImagesAsync(
    "A serene mountain landscape at sunset",
    new ImageGenerationConfig { NumberOfImages = 1 });
```

## App Check

```csharp
// Get App Check token
var tokenResult = await Firebase.AppCheck.GetTokenAsync();

// Monitor token changes
Firebase.AppCheck.OnTokenChanged += token =>
{
    Console.WriteLine($"New token expires at: {token?.ExpirationTime}");
};

// Check status
if (Firebase.AppCheck.IsActivated)
{
    Console.WriteLine($"Status: {Firebase.AppCheck.Status}");
}
```

## Error Handling

FireBlazor uses a `Result<T>` pattern for error handling:

```csharp
var result = await Firebase.Auth.SignInWithEmailAsync(email, password);

// Pattern matching
var message = result.Match(
    onSuccess: user => $"Welcome, {user.DisplayName}!",
    onFailure: error => $"Error: {error.Message}"
);

// Imperative style
if (result.IsSuccess)
{
    var user = result.Value;
}
else
{
    var error = result.Error;
    Console.WriteLine($"[{error.Code}] {error.Message}");
}

// Exception style (throws FirebaseException on failure)
var user = await Firebase.Auth.SignInWithEmailAsync(email, password).OrThrow();
```

## Emulator Support

For local development with Firebase Emulator Suite:

```csharp
builder.Services.AddFirebase(options => options
    .WithProject("demo-project")
    // ... other config
    .UseEmulators(emulators => emulators
        .Auth("localhost:9099")
        .Firestore("localhost:8080")
        .Storage("localhost:9199")
        .RealtimeDatabase("localhost:9000")));

// Or configure all at once with default ports
.UseEmulators(emulators => emulators.All("localhost"))
```

## Testing

FireBlazor provides fake implementations for unit testing:

```csharp
// Register fake services
services.AddSingleton<IFirebase, FakeFirebase>();

// In tests
var fakeFirebase = serviceProvider.GetRequiredService<IFirebase>() as FakeFirebase;

// Configure fake auth
fakeFirebase.FakeAuth.SetCurrentUser(new FirebaseUser { Uid = "test-user" });

// Reset between tests
fakeFirebase.Reset();
```

## Configuration from appsettings.json

```json
{
  "Firebase": {
    "ProjectId": "your-project-id",
    "ApiKey": "your-api-key",
    "AuthDomain": "your-project.firebaseapp.com",
    "StorageBucket": "your-project.firebasestorage.app",
    "DatabaseUrl": "https://your-project.firebasedatabase.app"
  }
}
```

```csharp
builder.Services.AddFirebase(configuration, options => options
    .UseAuth()
    .UseFirestore());
```

## Base Component for Subscriptions

Use `FirebaseComponentBase` for automatic subscription cleanup:

```csharp
@inherits FirebaseComponentBase

@code {
    protected override async Task OnInitializedAsync()
    {
        var unsubscribe = Firebase.Firestore
            .Collection<Item>("items")
            .OnSnapshot(snapshot => { /* handle */ });

        Subscribe(unsubscribe); // Automatically cleaned up on dispose
    }
}
```

## FAQ

### Does FireBlazor work with Blazor Server?

Currently, FireBlazor is designed for **Blazor WebAssembly** only. Blazor Server support is being evaluated for future releases.

### How does FireBlazor compare to the official Firebase JS SDK?

FireBlazor wraps the Firebase JS SDK via JavaScript interop but provides a native C# API with strong typing, LINQ support, and Blazor-specific integrations like authorization.

### Can I use FireBlazor with existing Firebase projects?

Yes! FireBlazor works with any existing Firebase project. Just configure your Firebase credentials and start using the services.

### Is FireBlazor production-ready?

FireBlazor is actively maintained and used in production applications. Check the [changelog](CHANGELOG.md) for the latest updates and version history.

### How do I report bugs or request features?

Please use [GitHub Issues](https://github.com/mashrulhaque/FireBlazor/issues) for bug reports and feature requests.

## Requirements

- .NET 10.0 (the library targets `net10.0` only)
- Blazor WebAssembly (or a Blazor Hybrid WebView, which runs the same JS bridge)
- Firebase project with desired services enabled

## Supported Firebase Services

| Service | Status |
|---------|--------|
| Authentication | Core sign-in and account flows (no phone, email link, MFA or account linking yet) |
| Cloud Firestore | Queries, listeners, transactions, batches, aggregates, offline cache |
| Cloud Storage | Upload, download, metadata, listing |
| Realtime Database | Reads, writes, queries, listeners, transactions, presence |
| App Check | reCAPTCHA v3 / Enterprise, debug provider |
| Firebase AI Logic | Text, streaming, chat, multimodal, function calling, grounding, Imagen |
| Cloud Functions, Messaging, Remote Config, Analytics | Not yet |

See [docs/api-coverage.md](docs/api-coverage.md) for a member-by-member comparison with the Firebase JS SDK
and the known gaps.

## Community

- [Documentation](https://mashrulhaque.github.io/FireBlazor/) - Full documentation and guides
- [GitHub Discussions](https://github.com/mashrulhaque/FireBlazor/discussions) - Ask questions and share ideas
- [GitHub Issues](https://github.com/mashrulhaque/FireBlazor/issues) - Report bugs and request features
- [Changelog](CHANGELOG.md) - See what's new

## Support the Project

If FireBlazor helps your project, please consider:

- Giving it a star on GitHub
- Sharing it with other Blazor developers
- Contributing fixes and features through pull requests

## License

MIT License (declared in the package metadata).

## Contributing

Contributions are welcome. Before opening a pull request, run both test suites:

```bash
dotnet test tests/FireBlazor.Tests
node --import ./tests/js/register.mjs --test tests/js/*.test.mjs
```

The Node suite exercises `wwwroot/fireblazor.js` offline against recording stubs of the Firebase JS SDK.

---

Built with love for Blazor developers who want Firebase superpowers.
