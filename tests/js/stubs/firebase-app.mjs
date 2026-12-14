import { record } from './calls.mjs';

export function initializeApp(config) {
    record('initializeApp', [config]);
    return { name: '[DEFAULT]', options: config };
}
