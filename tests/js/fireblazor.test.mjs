// Unit tests for the fireblazor.js interop bridge, run offline against recording SDK stubs.
//   node --import ./tests/js/register.mjs --test tests/js/
import { test, beforeEach } from 'node:test';
import assert from 'node:assert/strict';
import { calls, named, reset } from './stubs/calls.mjs';
import { authStub, makeUser } from './stubs/firebase-auth.mjs';

const fb = await import('../../src/FireBlazor/wwwroot/fireblazor.js');

await fb.initialize({ projectId: 'demo-test' });
await fb.initializeAuth(null);
await fb.initializeFirestore({});

beforeEach(() => {
    reset();
    authStub.currentUser = null;
    authStub.failNext = null;
});

const types = q => q.constraints.map(c => c.type);
const find = (q, type) => q.constraints.find(c => c.type === type);

// ---------------- Firestore listeners keep the query's upper bound ----------------

const ranged = {
    orderBy: [{ field: 'startDate', direction: 'asc' }],
    startAt: ['2026-01-01'],
    endAt: ['2026-01-31'],
};

test('collection listener applies endAt like GetAsync does', async () => {
    const r = await fb.firestoreSubscribeCollection('events', ranged, null);
    assert.equal(r.success, true);

    const [q] = named('onSnapshot')[0].args;
    assert.deepEqual(types(q), ['orderBy', 'startAt', 'endAt']);
    assert.deepEqual(find(q, 'endAt').args, ['2026-01-31']);
});

test('collection listener applies endBefore', async () => {
    await fb.firestoreSubscribeCollection('events', { orderBy: [{ field: 'n' }], endBefore: [10] }, null);

    const [q] = named('onSnapshot')[0].args;
    assert.deepEqual(find(q, 'endBefore').args, [10]);
});

test('collection listener with metadata still applies endAt', async () => {
    await fb.firestoreSubscribeCollection('events', ranged, null, true);

    const [q, options] = named('onSnapshot')[0].args;
    assert.deepEqual(options, { includeMetadataChanges: true });
    assert.ok(find(q, 'endAt'));
});

test('collection-group listener and read apply endAt/endBefore', async () => {
    await fb.firestoreSubscribeCollectionGroup('comments', { orderBy: [{ field: 'n' }], endAt: [5], endBefore: [9] }, null);
    const [listenQuery] = named('onSnapshot')[0].args;
    assert.deepEqual(find(listenQuery, 'endAt').args, [5]);
    assert.deepEqual(find(listenQuery, 'endBefore').args, [9]);

    await fb.firestoreCollectionGroupQuery('comments', { orderBy: [{ field: 'n' }], endAt: [5] });
    const [readQuery] = named('getDocs')[0].args;
    assert.deepEqual(find(readQuery, 'endAt').args, [5]);
});

// ---------------- Aggregates run over the whole query ----------------

test('count applies limit, order and cursors, not only where', async () => {
    const r = await fb.firestoreCount('workspaces/w1/items', {
        where: [{ field: 'status', op: '==', value: 'open' }],
        orderBy: [{ field: 'createdAt', direction: 'desc' }],
        startAfter: [100],
        limit: 10,
    });
    assert.deepEqual(r, { success: true, data: 3 });

    const [q] = named('getCountFromServer')[0].args;
    assert.equal(q.ref.path, 'workspaces/w1/items');
    assert.deepEqual(types(q), ['where', 'orderBy', 'startAfter', 'limit']);
    assert.deepEqual(find(q, 'limit').args, [10]);
});

test('count with no query params counts the bare collection', async () => {
    await fb.firestoreCount('items', null);
    const [q] = named('getCountFromServer')[0].args;
    assert.equal(q.kind, 'collection');
});

test('sum and average apply limit', async () => {
    const sum = await fb.firestoreSum('orders', 'amount', { limit: 5 });
    const avg = await fb.firestoreAverage('orders', 'amount', { limit: 5 });
    assert.deepEqual(sum, { success: true, data: 10 });
    assert.deepEqual(avg, { success: true, data: 2.5 });

    const [sumQuery, sumSpec] = named('getAggregateFromServer')[0].args;
    assert.deepEqual(find(sumQuery, 'limit').args, [5]);
    assert.deepEqual(sumSpec, { total: { aggregate: 'sum', field: 'amount' } });
    const [avgQuery, avgSpec] = named('getAggregateFromServer')[1].args;
    assert.deepEqual(find(avgQuery, 'limit').args, [5]);
    assert.deepEqual(avgSpec, { avg: { aggregate: 'average', field: 'amount' } });
});

// ---------------- Auth ----------------

test('signInWithFacebook uses the Facebook provider', async () => {
    const r = await fb.signInWithFacebook();
    assert.equal(r.success, true);
    assert.equal(named('signInWithPopup')[0].args[1].providerId, 'facebook.com');
    assert.deepEqual(r.data.providers, ['facebook.com']);
});

test('signInAnonymously returns an anonymous user', async () => {
    const r = await fb.signInAnonymously();
    assert.equal(r.success, true);
    assert.equal(r.data.isAnonymous, true);
    assert.equal(r.data.uid, 'anon');
});

test('signInWithCustomToken passes the token through', async () => {
    const r = await fb.signInWithCustomToken('tok-123');
    assert.equal(r.success, true);
    assert.equal(named('signInWithCustomToken')[0].args[1], 'tok-123');
});

test('sign-in errors come back as a failed result', async () => {
    authStub.failNext = { code: 'auth/invalid-custom-token', message: 'bad token' };
    const r = await fb.signInWithCustomToken('nope');
    assert.deepEqual(r, { success: false, error: { code: 'auth/invalid-custom-token', message: 'bad token' } });
});

test('updateProfile: null leaves a field alone, empty string clears it', async () => {
    authStub.currentUser = makeUser({ displayName: 'Ada', photoURL: 'https://img/1.png' });

    const r = await fb.updateProfile(null, '');
    assert.equal(r.success, true);
    assert.deepEqual(named('updateProfile')[0].args[1], { photoURL: null });
    assert.equal(r.data.displayName, 'Ada');
    assert.equal(r.data.photoUrl, null);

    await fb.updateProfile('Grace', null);
    assert.deepEqual(named('updateProfile')[1].args[1], { displayName: 'Grace' });
});

test('updateProfile, reloadUser, getIdTokenResult and sendEmailVerification need a signed-in user', async () => {
    for (const call of [() => fb.updateProfile('x', null), () => fb.reloadUser(), () => fb.getIdTokenResult(false), () => fb.sendEmailVerification(null)]) {
        const r = await call();
        assert.equal(r.success, false);
        assert.equal(r.error.code, 'auth/no-user');
    }
});

test('reloadUser returns the refreshed user', async () => {
    const u = makeUser();
    u.reload = async () => {
        u.emailVerified = true;
    };
    authStub.currentUser = u;

    const r = await fb.reloadUser();
    assert.equal(r.success, true);
    assert.equal(r.data.isEmailVerified, true);
});

test('reloadUser reports a user who was signed out by the reload', async () => {
    const u = makeUser();
    u.reload = async () => {
        authStub.currentUser = null;
    };
    authStub.currentUser = u;

    const r = await fb.reloadUser();
    assert.equal(r.success, false);
    assert.equal(r.error.code, 'auth/no-user');
});

test('getIdTokenResult returns the token, times, provider and claims', async () => {
    const u = makeUser();
    u.getIdTokenResult = async force => {
        calls.push({ name: 'getIdTokenResult', args: [force] });
        return {
            token: 'jwt',
            authTime: 'Mon, 14 Dec 2026 02:30:00 GMT',
            issuedAtTime: 'Mon, 14 Dec 2026 02:31:00 GMT',
            expirationTime: 'Mon, 14 Dec 2026 03:31:00 GMT',
            signInProvider: 'password',
            signInSecondFactor: null,
            claims: { admin: true, roles: ['owner'] },
        };
    };
    authStub.currentUser = u;

    const r = await fb.getIdTokenResult(true);
    assert.equal(r.success, true);
    assert.deepEqual(named('getIdTokenResult')[0].args, [true]);
    assert.equal(r.data.token, 'jwt');
    assert.equal(r.data.signInProvider, 'password');
    assert.deepEqual(r.data.claims, { admin: true, roles: ['owner'] });
});

test('sendEmailVerification passes the continue URL', async () => {
    authStub.currentUser = makeUser();
    const r = await fb.sendEmailVerification('https://app.example.com/verified');
    assert.equal(r.success, true);
    assert.deepEqual(named('sendEmailVerification')[0].args[1], { url: 'https://app.example.com/verified', handleCodeInApp: false });
});
