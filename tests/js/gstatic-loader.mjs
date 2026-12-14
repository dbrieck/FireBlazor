// Node module loader hooks: serve the Firebase JS SDK URLs that fireblazor.js imports from
// www.gstatic.com with local recording stubs, so the bridge can be unit tested offline.
const SDK = /^https:\/\/www\.gstatic\.com\/firebasejs\/[\d.]+\/firebase-(app|auth|firestore)\.js$/;

export async function resolve(specifier, context, nextResolve) {
    const match = SDK.exec(specifier);
    if (match) {
        return { url: new URL(`./stubs/firebase-${match[1]}.mjs`, import.meta.url).href, shortCircuit: true };
    }
    return nextResolve(specifier, context);
}
