import forge from 'node-forge';
import * as Crypto from 'expo-crypto';

// React Native has no Node crypto for forge to use.
// Its types leave out `options`.
(forge as unknown as { options: { usePureJavaScript: boolean } }).options.usePureJavaScript = true;

/**
 * What the tablet keeps and sends in place of the PIN: it can only be opened with the server's private key,
 * and only counts for this punch and person (RSA-OAEP with SHA-256).
 */
export function sealPin(publicKey: string, eventLogId: string, personId: number, pin: string): string {
  const key = forge.pki.publicKeyFromAsn1(forge.asn1.fromDer(forge.util.decode64(publicKey))) as forge.pki.rsa.PublicKey;
  const sealed = key.encrypt(forge.util.encodeUtf8(`${eventLogId}|${personId}|${pin}`), 'RSA-OAEP', {
    md: forge.md.sha256.create(),
    // forge's own random source is weak without Web Crypto.
    seed: String.fromCharCode(...Crypto.getRandomBytes(32)),
  });
  return forge.util.encode64(sealed);
}
