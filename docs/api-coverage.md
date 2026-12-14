# FireBlazor API coverage vs. the Firebase JS SDK

FireBlazor wraps the Firebase JS SDK (currently **12.7.0**, loaded from `www.gstatic.com` by
`src/FireBlazor/wwwroot/fireblazor.js`). This page maps the SDK's modular API to FireBlazor members, so
you can see what is covered, what is missing, and what to use instead.

Legend: **Yes** = wrapped. **Partial** = wrapped with limits noted. **No** = not wrapped yet.
"Workaround" names the closest thing that works today.

Last reviewed: December 2026.

## Authentication (`firebase/auth`)

| JS SDK | FireBlazor | Status |
|---|---|---|
| `signInWithEmailAndPassword` | `SignInWithEmailAsync` | Yes |
| `createUserWithEmailAndPassword` | `CreateUserWithEmailAsync` | Yes |
| `sendPasswordResetEmail` | `SendPasswordResetEmailAsync` | Partial: no continue URL from C# (the JS export accepts one) |
| `signInWithPopup` + Google / GitHub / Microsoft / Apple / Facebook | `SignInWith{Google,GitHub,Microsoft,Apple,Facebook}Async` | Yes. Apple falls back to redirect when the popup is blocked. No custom scopes or parameters |
| `signInAnonymously` | `SignInAnonymouslyAsync` | Yes |
| `signInWithCustomToken` | `SignInWithCustomTokenAsync` | Yes |
| `sendEmailVerification` | `SendEmailVerificationAsync(continueUrl)` | Yes |
| `updateProfile` | `UpdateProfileAsync(displayName, photoUrl)` | Yes (`null` = unchanged, `""` = clear) |
| `User.reload` | `ReloadUserAsync` | Yes |
| `User.getIdToken` | `GetIdTokenAsync` | Yes |
| `User.getIdTokenResult` | `GetIdTokenResultAsync` → `IdTokenResult` | Yes, with typed claim access |
| `onAuthStateChanged` | `OnAuthStateChanged` event, `FirebaseAuthenticationStateProvider` | Yes |
| `signOut` | `SignOutAsync` | Yes (also clears the persistent Firestore cache when enabled) |
| `onIdTokenChanged` | | No. Workaround: `GetIdTokenAsync` before each call needing a fresh token |
| `signInWithRedirect` / `getRedirectResult` | | No (except the Apple popup fallback) |
| `reauthenticateWithCredential` / `reauthenticateWithPopup` | | No |
| `updatePassword`, `verifyBeforeUpdateEmail`, `deleteUser` | | No. These need recent login, so they depend on re-authentication |
| `linkWithPopup` / `linkWithCredential` / `unlink` | | No |
| `signInWithPhoneNumber`, `RecaptchaVerifier` | | No |
| `sendSignInLinkToEmail` / `signInWithEmailLink` | | No |
| `confirmPasswordReset`, `verifyPasswordResetCode`, `applyActionCode`, `checkActionCode` | | No. Firebase's hosted action pages cover these by default |
| Multi-factor (`multiFactor`, TOTP, SMS) | | No |
| `setPersistence`, `useDeviceLanguage`, `languageCode`, `tenantId` | | No (SDK defaults: local persistence, browser language not applied) |

## Cloud Firestore (`firebase/firestore`)

| JS SDK | FireBlazor | Status |
|---|---|---|
| `collection`, `doc`, `getDoc`, `getDocs` | `Collection<T>`, `Document`, `GetAsync` | Yes |
| `addDoc`, `setDoc` (with `merge`), `updateDoc`, `deleteDoc` | `AddAsync`, `SetAsync(merge)`, `UpdateAsync`, `DeleteAsync` | Yes. No `mergeFields` |
| `where` (`==`, `!=`, `<`, `<=`, `>`, `>=`, `in`, `not-in`, `array-contains`) | LINQ `Where` | Yes. `array-contains-any` and `or()` composite filters: No |
| `orderBy`, `limit` | `OrderBy`, `OrderByDescending`, `OrderByDocumentId`, `Take` | Yes. `limitToLast`: No |
| `startAt`, `startAfter`, `endAt`, `endBefore` | Same names | Yes, on collections and collection groups, in reads and listeners |
| `collectionGroup` | `CollectionGroup<T>` | Yes (no aggregates on collection groups yet) |
| `onSnapshot` (document, query) | `OnSnapshot`, `OnSnapshotWithMetadata` | Yes. `docChanges()`: No (each callback gets the full result) |
| `getCountFromServer`, `getAggregateFromServer` + `sum` / `average` | `Aggregate().CountAsync/SumAsync/AverageAsync` | Yes, over the whole query |
| `runTransaction` | `TransactionAsync` | Yes |
| `writeBatch` | `BatchAsync` | Yes |
| `serverTimestamp`, `increment`, `arrayUnion`, `arrayRemove`, `deleteField`, `Timestamp` | `FieldValue.*` | Yes |
| `persistentLocalCache`, `persistentMultipleTabManager`, `clearIndexedDbPersistence` | `UsePersistentLocalCache`, `ClearPersistenceAsync` | Yes |
| `connectFirestoreEmulator` | `UseEmulators(e => e.Firestore(...))` | Yes |
| `getDocFromCache` / `getDocsFromServer` (source-specific reads) | | No |
| `enableNetwork` / `disableNetwork`, `waitForPendingWrites`, `onSnapshotsInSync` | | No |
| `loadBundle`, `namedQuery` | | No |
| `FieldPath` for field names containing dots | | No |
| Vector search (`findNearest`), pipelines | | No |
| Skip / offset | `Skip` | WASM throws `NotSupportedException` (Firestore has no offsets); the fake supports it |

## Cloud Storage (`firebase/storage`)

| JS SDK | FireBlazor | Status |
|---|---|---|
| `ref`, `child`, `parent`, `name`, `fullPath` | `Ref`, `Child`, `Parent`, `Name`, `FullPath` | Yes |
| `uploadBytesResumable` (progress) | `PutAsync(Stream / IBrowserFile, metadata, onProgress, ct)` | Partial: progress and cancellation, no pause/resume |
| `uploadString` | `PutStringAsync` | Yes |
| `getDownloadURL`, `getBytes` | `GetDownloadUrlAsync`, `GetBytesAsync`, `GetStreamAsync` | Yes |
| `getMetadata`, `updateMetadata`, `deleteObject` | `GetMetadataAsync`, `UpdateMetadataAsync`, `DeleteAsync` | Yes |
| `listAll`, `list` | `ListAllAsync`, `ListAsync` | Yes |
| `ref(storage, url)` from a `gs://` or `https://` URL | | No |
| `getBlob`, `getStream` (SDK streaming) | | No (`GetStreamAsync` buffers through `getBytes`) |

## Realtime Database (`firebase/database`)

| JS SDK | FireBlazor | Status |
|---|---|---|
| `ref`, `child`, `get`, `set`, `update`, `push`, `remove` | Same, as `*Async` | Yes |
| `orderByChild` / `Key` / `Value`, `limitToFirst` / `Last`, `startAt`, `endAt`, `equalTo` | Same names | Yes |
| `startAfter`, `endBefore` | | No. Workaround: `StartAt` / `EndAt` and skip the boundary row |
| `onValue`, `onChildAdded` / `Changed` / `Removed` / `Moved` | `OnValue<T>`, `OnChild*<T>` | Yes |
| `runTransaction` | `TransactionAsync<T>` | Yes |
| `onDisconnect` (`set`, `update`, `remove`, `cancel`) | `OnDisconnect()` | Yes |
| `.info/connected`, `goOffline`, `goOnline` | `OnConnectionStateChanged`, `GoOfflineAsync`, `GoOnlineAsync` | Yes |
| `serverTimestamp`, `increment` | `ServerValue.Timestamp`, `ServerValue.Increment` | Yes |
| `orderByPriority`, `setPriority`, `.info/serverTimeOffset`, `refFromURL` | | No |

## App Check (`firebase/app-check`)

| JS SDK | FireBlazor | Status |
|---|---|---|
| `ReCaptchaV3Provider`, `ReCaptchaEnterpriseProvider` | `ReCaptchaV3`, `ReCaptchaEnterprise` | Yes |
| Debug provider (`FIREBASE_APPCHECK_DEBUG_TOKEN`) | `Debug`, `AutoDebug`, `WithDebugToken` | Yes |
| `getToken`, `onTokenChanged`, `setTokenAutoRefreshEnabled` | `GetTokenAsync`, `OnTokenChanged`, `TokenAutoRefresh` | Yes |
| `getLimitedUseToken` | | No |
| `CustomProvider` | | No |

## Firebase AI Logic (`firebase/ai`)

| JS SDK | FireBlazor | Status |
|---|---|---|
| `getGenerativeModel`, `generateContent`, `generateContentStream` | `GetModel`, `GenerateContentAsync`, `GenerateContentStreamAsync` | Yes |
| `startChat`, `sendMessage`, `sendMessageStream` | `StartChat`, `SendMessageAsync`, `SendMessageStreamAsync` | Yes |
| Multimodal parts (inline data, file URIs) | `ContentPart.*` | Yes |
| `countTokens` | `CountTokensAsync` | Yes |
| Function calling, tool config | `Tool`, `FunctionDeclaration`, `FunctionRegistry` | Yes |
| Grounding with Google Search | `GroundingConfig.WithGoogleSearch()` | Yes |
| Safety settings and ratings | `SafetySettings`, `SafetyRatings` | Yes |
| Imagen (`getImagenModel`) | `GetImageModel`, `GenerateImagesAsync` | Yes |
| Structured output (`responseMimeType`, `responseSchema`) | | No |
| Thinking config, Live API (`getLiveGenerativeModel`), on-device hybrid inference | | No |

## Services not wrapped

Cloud Functions (`httpsCallable`), Cloud Messaging, Remote Config, Analytics, Performance Monitoring,
Installations and Data Connect have no FireBlazor surface yet. Call them through your own JS interop
module for now. To reuse the app FireBlazor initialized, import the SDK modules from the same URLs and
version FireBlazor uses (`https://www.gstatic.com/firebasejs/12.7.0/...`); a different version or bundle is a
separate SDK instance with no default app.

## Compatibility rules for new members

Several public interfaces (`IFirebaseAuth`, `ICollectionReference<T>`, `ICollectionGroupReference<T>`, …) are
implemented outside this repository, for example by test doubles in consuming apps. New interface members
therefore ship with a **default implementation**:

- Members that return `Result<T>` default to a failure with code `auth/operation-not-supported`
  (Auth) or forward to an older member when one can answer (as `OnSnapshotWithMetadata` does).
- Builder members that return a query default to throwing `NotSupportedException`.

The WebAssembly implementation and the `FireBlazor.Testing` fakes always implement the member for real.
