import forge from 'node-forge';
import * as Crypto from 'expo-crypto';

// React Native has no Node crypto for forge to use.
// Its types leave out `options`.
(forge as unknown as { options: { usePureJavaScript: boolean } }).options.usePureJavaScript = true;

export interface SealedPunch {
  eventLogId: string;
  personId: number;
  eventType: string;
  eventDate: string;
  locationId?: number;
}

/**
 * What the tablet keeps and sends in place of the PIN: it can only be opened with the server's private key,
 * and only counts for this very punch (RSA-OAEP with SHA-256).
 */
export function sealPin(publicKey: string, punch: SealedPunch, pin: string): string {
  const { eventLogId, personId, eventType, eventDate, locationId } = punch;
  const key = forge.pki.publicKeyFromAsn1(forge.asn1.fromDer(forge.util.decode64(publicKey))) as forge.pki.rsa.PublicKey;
  const sealed = key.encrypt(forge.util.encodeUtf8(`${eventLogId}|${personId}|${eventType}|${eventDate}|${locationId ?? ''}|${pin}`), 'RSA-OAEP', {
    md: forge.md.sha256.create(),
    // forge's own random source is weak without Web Crypto.
    seed: String.fromCharCode(...Crypto.getRandomBytes(32)),
  });
  return forge.util.encode64(sealed);
}
