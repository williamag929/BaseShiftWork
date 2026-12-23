jest.mock('expo-crypto', () => ({
  getRandomBytes: (n: number) => new Uint8Array(require('crypto').randomBytes(n)),
}));

import { constants, generateKeyPairSync, privateDecrypt } from 'crypto';
import { sealPin } from '../pinProof';

const { publicKey, privateKey } = generateKeyPairSync('rsa', { modulusLength: 2048 });
const spki = publicKey.export({ type: 'spki', format: 'der' }).toString('base64');

// The server opens it with RSA-OAEP and SHA-256, the same as here.
const open = (proof: string) =>
  privateDecrypt({ key: privateKey, padding: constants.RSA_PKCS1_OAEP_PADDING, oaepHash: 'sha256' }, Buffer.from(proof, 'base64')).toString();

const punch = { eventLogId: 'punch-1', personId: 7, eventType: 'ClockIn', eventDate: '2026-12-23T13:05:00.000Z', locationId: 3 };

describe('sealPin', () => {
  it('binds the PIN to the punch, person, type, time and site, readable only with the server key', () => {
    expect(open(sealPin(spki, punch, '8317'))).toBe('punch-1|7|ClockIn|2026-12-23T13:05:00.000Z|3|8317');
  });

  it('never gives the same proof twice, so a PIN can\'t be found by comparing', () => {
    expect(sealPin(spki, punch, '8317')).not.toBe(sealPin(spki, punch, '8317'));
  });
});
