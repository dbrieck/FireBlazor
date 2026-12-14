import { record } from './calls.mjs';

const constraint = type => (...args) => ({ type, args });

export const where = constraint('where');
export const orderBy = constraint('orderBy');
export const limit = constraint('limit');
export const startAt = constraint('startAt');
export const startAfter = constraint('startAfter');
export const endAt = constraint('endAt');
export const endBefore = constraint('endBefore');
export const documentId = () => '__name__';

export function getFirestore(app) {
    record('getFirestore', [app]);
    return { kind: 'firestore' };
}

export function connectFirestoreEmulator() {}
export async function enableIndexedDbPersistence() {}

export function collection(db, ...segments) {
    return { kind: 'collection', path: segments.join('/') };
}

export function collectionGroup(db, collectionId) {
    return { kind: 'collectionGroup', collectionId };
}

export function query(ref, ...constraints) {
    return { kind: 'query', ref, constraints };
}

export async function getDocs(q) {
    record('getDocs', [q]);
    return { docs: [] };
}

export async function getCountFromServer(q) {
    record('getCountFromServer', [q]);
    return { data: () => ({ count: 3 }) };
}

export const sum = field => ({ aggregate: 'sum', field });
export const average = field => ({ aggregate: 'average', field });

export async function getAggregateFromServer(q, spec) {
    record('getAggregateFromServer', [q, spec]);
    return { data: () => ({ total: 10, avg: 2.5 }) };
}

export function onSnapshot(...args) {
    record('onSnapshot', args);
    return () => record('unsubscribe', []);
}

export class Timestamp {
    constructor(seconds, nanoseconds) {
        this.seconds = seconds;
        this.nanoseconds = nanoseconds;
    }
}
