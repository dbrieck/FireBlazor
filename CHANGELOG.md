# Changelog

All notable changes to FireBlazor will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- **Auth: anonymous and custom-token sign-in** - `SignInAnonymouslyAsync()` and
  `SignInWithCustomTokenAsync(token)` wrap the JS SDK's `signInAnonymously` / `signInWithCustomToken`.
- **Auth: account management** - `SendEmailVerificationAsync(continueUrl)`, `UpdateProfileAsync(displayName, photoUrl)`
  (`null` leaves a field unchanged, `""` clears it) and `ReloadUserAsync()` (picks up `IsEmailVerified` after the
  user clicks the link). Each returns the refreshed user and raises `OnAuthStateChanged`.
- **Auth: decoded ID token** - `GetIdTokenResultAsync(forceRefresh)` returns an `IdTokenResult` with the token,
  auth/issued/expiry times, sign-in provider, second factor and every claim; `TryGetClaim<T>` reads custom claims.
- **`ICollectionGroupReference<T>.EndAt` / `EndBefore`** - collection-group queries get the same upper-bound cursors
  as collection queries, in reads and listeners.
- All new interface members have default implementations (Auth members fail with `auth/operation-not-supported`;
  the collection-group cursors throw `NotSupportedException`), so existing implementers and test doubles keep
  compiling. The WASM implementation and the `FireBlazor.Testing` fakes implement them all. `FakeFirebaseAuth`
  gains `ConfigureCustomToken`, `SetServerUser`, `SetCustomClaims` and `EmailVerificationsSent` to drive them.
- **`docs/api-coverage.md`** - a member-by-member map of FireBlazor against the Firebase JS SDK, with the known gaps.
- **Node test suite for `fireblazor.js`** (`tests/js`) - runs the JS bridge offline against recording stubs of the SDK,
  plus a CI workflow that runs it with the .NET tests and builds the sample.

- **`ICollectionReference<T>.OnSnapshotWithMetadata`** - A collection listener that also receives the query
  snapshot's `SnapshotMetadata` (`IsFromCache`, `HasPendingWrites`), so a caller can tell an empty result
  the SDK served from its local cache (offline mode after "Could not reach Cloud Firestore backend") from an
  empty result the server confirmed. It also fires on metadata-only changes (cache → server with the same
  documents). Additive: `OnSnapshot` and its JS call are unchanged, and implementers written before this
  member get a default that forwards to `OnSnapshot` with `null` (unknown) metadata.
- **Firestore persistent local cache** - Opt in via `UseFirestore(fs => fs.UsePersistentLocalCache())`
  to enable Firestore's IndexedDB-backed cache (`persistentLocalCache` +
  `persistentMultipleTabManager`). Cached documents survive full page reloads and cold starts, so
  re-subscriptions serve warm data from cache and reads keep working offline. Supports single-tab
  mode and a custom cache size. Off by default.
- **`IFirestore.ClearPersistenceAsync()`** - Terminates Firestore, clears the IndexedDB cache from
  disk, and re-initializes Firestore. Called automatically on sign-out when persistent local cache
  is enabled so a prior account's data does not survive an in-place account switch.

### Changed

- **Dependencies** - `Microsoft.AspNetCore.*` / `Microsoft.Extensions.*` 10.0.9 → 10.0.16, which moves the
  transitive `Microsoft.Extensions.Validation` past the high-severity advisory GHSA-rqwp-67g9-2w53, and
  `Google.Cloud.Firestore` 4.2.0 → 4.7.0. Test project: xunit 2.9.3, Microsoft.NET.Test.Sdk 17.14.2,
  coverlet.collector 6.0.4.
- **Sample** - `FireBlazor.Sample.Wasm` now targets net10.0 (it could not restore against the net10.0
  library), and `FirestoreRealtime.razor` awaits the `Func<ValueTask>` unsubscribe handles that `OnSnapshot`
  returns.

### Fixed

- **Firestore listeners ignored `EndAt` / `EndBefore`** - `fireblazor.js` built the listener query without the
  end cursors, so `OnSnapshot` / `OnSnapshotWithMetadata` (collections) and collection-group listeners streamed
  every document past the upper bound while `GetAsync` for the same query stopped at it. Both bounds now apply.
- **Aggregates ignored everything except `Where`** - `CountAsync` / `SumAsync` / `AverageAsync` dropped `OrderBy`,
  cursors and `Take`, so `.Take(10).Aggregate().CountAsync()` counted the whole filtered collection. They now
  aggregate the full query, like the SDK. Note that an `OrderBy` excludes documents missing that field, as it
  does for reads.
- **`FakeFirestore` aggregates ignored the query entirely** - even `Where`, so a filtered count in a test returned
  the collection size. Fake aggregates now run over exactly the documents `GetAsync` returns.
- **`SignInWithFacebookAsync` threw `NotImplementedException` on WASM** - it now signs in with `FacebookAuthProvider`.
- **Sample app did not build** - it targeted `net9.0` against the `net10.0`-only library, and the Firestore
  realtime page assigned the `Func<ValueTask>` unsubscribe handle to an `Action`.
- **README** - the function-calling sample did not compile (`Tools` takes `Tool`s, `Parameters` a
  `FunctionParameters`), the badges and requirements claimed .NET 8/9 support, and the LICENSE / CONTRIBUTING
  links pointed at files that do not exist. The newer README samples are now compiled and run by
  `ReadmeSnippetTests`.

- **WASM `Where` mistranslated comparisons on `Nullable<T>` and enum members** - the compiler lifts the
  non-null operand of a nullable comparison into a `Convert` node (`x.Flag == true` on a `bool?` is
  `x.Flag == Convert(true, bool?)`), and the LINQ translator did not evaluate it, so the clause went out
  as `flag == null` (Firestore `IS_NULL`): no error, wrong rows. The same applied to `int?`, `double?`,
  `DateTime?` and captured locals, with every operator and operand order. Enum comparisons (which
  convert the member side to the underlying integral type) produced no clause at all. The translator
  now unwraps `Convert`/`ConvertChecked` on the member side, evaluates the value side, and maps an
  integral value back to the field's enum type. Real `== null` / `!= null` comparisons are unchanged.
- **FieldValue sentinels in object-typed containers were written as plain maps** - `FieldValueConverter`
  was a `JsonConverter<FieldValue>` with the default `CanConvert`, which matches only the exact declared
  type `FieldValue`. System.Text.Json resolves an `object` slot (a `Dictionary<string, object>` update, an
  `object` property, a nested map) by its runtime subclass, so `ServerTimestamp` was stored as `{}`,
  `ArrayUnion`/`ArrayRemove` as `{elements:[...]}` and `Increment`/`Delete` as maps instead of operations.
  The converter now claims every `FieldValue` subtype. `FakeFirestore` also resolves sentinels on `set`
  and inside nested maps, matching the SDK.
- **`FakeFirestore` could not read a server timestamp into a `Timestamp` property** - the fake stores a
  resolved `ServerTimestamp` as an ISO string, and its reads lacked `FirestoreCloudTimestampJsonConverter`, so a
  `Google.Cloud.Firestore.Timestamp` model field threw `JsonException`. Reads now carry that converter, as the
  WASM read path does.
- **WASM transactions hung when the body returned a failed `Result`** - `TransactionAsync` sent the
  body's return value back to JS inside the callback payload. Blazor serializes that payload after
  the callback's own `try/catch`, so a value that could not serialize (a failed `Result<T>`, whose
  `Value` getter throws) faulted in the dispatcher and the JS promise never settled: the awaiting
  call hung instead of completing. The return value now stays on the .NET side, and every exit path
  completes with a `Result`.
- **WASM transactions missed reads the dry run never reached** - the dry run that collects read paths
  sees `Exists = false` placeholders, so a body that returns early on "not found" never reaches its
  later (e.g. guard) reads. In the execute pass those reads used to fail with "Document was not
  pre-read in transaction". They are now read on demand inside the same live transaction (a reader
  passed to `ProcessTransactionWithReader`), so they join its read set. A body the dry run saw make
  no reads, which reads for real, now runs as a transaction instead of failing in the batch-write
  shortcut. The one-argument `ProcessTransaction` entry point stays for a cached older `fireblazor.js`.
- **Bare boolean member predicates** - `.Where(x => !x.Flag)` and `.Where(x => x.Flag)` (a boolean
  document field referenced directly, without a comparison) silently produced no filter, because the
  predicate visitor only handled `Not` for `Contains`/not-in and had no path for a bare
  `MemberExpression`. The dropped clause meant WASM queries returned rows they should have excluded
  (e.g. voided/deleted/unpublished records leaking into results, counts, and balances). The visitor
  now translates a bare bool member bound to the lambda parameter to `field == true` and its negation
  to `field == false`, in the whole predicate or as an `&&` operand. Comparison operands and
  `Contains` arguments are unaffected (no double clauses); captured variables and nested member
  access are excluded.
- **`in` / `not-in` queries with array collections** - `.Where(x => array.Contains(x.Field))`
  where `array` is a `T[]` silently produced no filter, because arrays bind to the span-based
  `MemoryExtensions.Contains` overload (wrapping the array in an implicit `ReadOnlySpan<T>`
  conversion) rather than `Enumerable.Contains`. The predicate visitor now recognizes all
  `Contains` overloads and unwraps the conversion, so array-backed `in`/`not-in` filters and
  `array-contains` on array fields are translated correctly.

## [1.0.0] - 2025-01-15

### Added

- **Firebase Authentication** - Email/password, Google, GitHub, Microsoft OAuth providers
- **Cloud Firestore** - Full CRUD, LINQ-style queries, real-time subscriptions, transactions, batch operations, aggregate queries
- **Cloud Storage** - Upload/download with progress tracking, metadata management, file listing
- **Realtime Database** - CRUD operations, real-time listeners, presence detection, server values, transactions
- **App Check** - reCAPTCHA v3/Enterprise integration
- **Firebase AI Logic** - Gemini model integration with streaming, function calling, multimodal input, grounding
- **Result Pattern** - Functional error handling with `Result<T>`
- **Blazor Authorization** - Integration with `[Authorize]` and `<AuthorizeView>`
- **Emulator Support** - Full local development with Firebase Emulator Suite
- **Testing Infrastructure** - Fake implementations (`FakeFirebase`, `FakeAuth`, etc.)
- **FirebaseComponentBase** - Base component with automatic subscription cleanup

### Fixed

- Function call parameter serialization uses camelCase
- Google Search grounding configuration simplified
- `FunctionCalls` deserialization in `GenerateContentResponse`

[Unreleased]: https://github.com/user/FireBlazor/compare/v1.0.0...HEAD
[1.0.0]: https://github.com/user/FireBlazor/releases/tag/v1.0.0
