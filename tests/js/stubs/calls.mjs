// Shared call log for the SDK stubs. Tests read and reset it.
export const calls = [];

export function record(name, args) {
    calls.push({ name, args });
}

export function reset() {
    calls.length = 0;
}

export function named(name) {
    return calls.filter(c => c.name === name);
}
