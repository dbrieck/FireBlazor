import { record } from './calls.mjs';

// Tests set behaviour per call through this object.
export const authStub = {
    currentUser: null,
    failNext: null,
};

function user(overrides = {}) {
    return {
        uid: 'u1',
        email: 'a@example.com',
        displayName: 'Ada',
        photoURL: null,
        emailVerified: false,
        isAnonymous: false,
        providerData: [{ providerId: 'password' }],
        metadata: { creationTime: 'Mon, 14 Dec 2026 02:00:00 GMT', lastSignInTime: 'Mon, 14 Dec 2026 02:30:00 GMT' },
        ...overrides,
    };
}

export function makeUser(overrides) {
    return user(overrides);
}

function maybeFail(name) {
    if (authStub.failNext) {
        const error = authStub.failNext;
        authStub.failNext = null;
        record(`${name}:failed`, []);
        throw error;
    }
}

const authObject = {
    get currentUser() {
        return authStub.currentUser;
    },
};

export function getAuth(app) {
    record('getAuth', [app]);
    return authObject;
}

export function connectAuthEmulator() {}

export async function signInAnonymously(auth) {
    record('signInAnonymously', [auth]);
    maybeFail('signInAnonymously');
    authStub.currentUser = user({ uid: 'anon', email: null, displayName: null, isAnonymous: true, providerData: [] });
    return { user: authStub.currentUser };
}

export async function signInWithCustomToken(auth, token) {
    record('signInWithCustomToken', [auth, token]);
    maybeFail('signInWithCustomToken');
    authStub.currentUser = user({ uid: 'custom' });
    return { user: authStub.currentUser };
}

export class FacebookAuthProvider {
    constructor() {
        this.providerId = 'facebook.com';
    }
}

export async function signInWithPopup(auth, provider) {
    record('signInWithPopup', [auth, provider]);
    maybeFail('signInWithPopup');
    authStub.currentUser = user({ uid: 'fb', providerData: [{ providerId: provider.providerId }] });
    return { user: authStub.currentUser };
}

export async function updateProfile(u, profile) {
    record('updateProfile', [u, profile]);
    maybeFail('updateProfile');
    if ('displayName' in profile) u.displayName = profile.displayName;
    if ('photoURL' in profile) u.photoURL = profile.photoURL;
}

export async function sendEmailVerification(u, settings) {
    record('sendEmailVerification', [u, settings]);
    maybeFail('sendEmailVerification');
}
