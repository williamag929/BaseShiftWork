jest.mock('@/utils/storage', () => ({
  saveEnrollment: jest.fn(),
  loadEnrollment: jest.fn(),
  clearEnrollment: jest.fn(),
}));
jest.mock('@/utils/logger', () => ({ logger: { error: jest.fn(), warn: jest.fn(), info: jest.fn() } }));

import { useDeviceStore } from '@/store/deviceStore';
import { isPermanentError } from '../outbox.service';
import { loadEnrollment, saveEnrollment } from '@/utils/storage';

// Expo's stream polyfill breaks axios's fetch adapter under Jest; without streams it stays unused.
(globalThis as { ReadableStream?: unknown }).ReadableStream = undefined;
const apiClient = require('../api-client').default as typeof import('../api-client').default;

const ENROLLMENT = { companyId: 'co-1', locationId: 3, locationName: 'Yard', kioskDeviceId: 'tab' };

const sent: Array<Record<string, unknown>> = [];
function answer(status: number, data: unknown = {}) {
  apiClient.defaults.adapter = async (config) => {
    sent.push(config.headers.toJSON() as Record<string, unknown>);
    const response = { status, data, headers: {}, config, statusText: '' };
    if (status >= 400) throw Object.assign(new Error('failed'), { response, config, isAxiosError: true });
    return response;
  };
}

beforeEach(() => {
  jest.clearAllMocks();
  sent.length = 0;
  useDeviceStore.setState({ ...ENROLLMENT, isEnrolled: true, isLoaded: true, deviceKey: undefined, keyProblem: null });
});

describe('tablet key', () => {
  it('goes with every request once the tablet is activated', async () => {
    answer(200);
    await apiClient.get('/api/kiosk/co-1/employees');
    await useDeviceStore.getState().activate('secret-key');
    await apiClient.get('/api/kiosk/co-1/employees');

    expect(sent[0]['X-Kiosk-Key']).toBeUndefined();
    expect(sent[1]['X-Kiosk-Key']).toBe('secret-key');
    expect(saveEnrollment).toHaveBeenCalledWith({ ...ENROLLMENT, deviceKey: 'secret-key' });
  });

  it.each([
    [401, 'kiosk_key_refused', 'refused'],
    [503, 'kiosk_activation_required', 'required'],
  ])('notes a %i %s from the server, and keeps the key', async (status, code, problem) => {
    useDeviceStore.setState({ deviceKey: 'secret-key' });
    answer(status, { code });

    await expect(apiClient.get('/api/kiosk/co-1/employees')).rejects.toBeTruthy();

    expect(useDeviceStore.getState().keyProblem).toBe(problem);
    expect(useDeviceStore.getState().deviceKey).toBe('secret-key');
  });

  it('ignores a 401 about something else', async () => {
    answer(401);
    await expect(apiClient.get('/x')).rejects.toBeTruthy();
    expect(useDeviceStore.getState().keyProblem).toBeNull();
  });

  it('forgets that activation was required once the server accepts a request', async () => {
    useDeviceStore.setState({ keyProblem: 'required' });
    answer(200);
    await apiClient.get('/api/kiosk/co-1/language');
    expect(useDeviceStore.getState().keyProblem).toBeNull();
  });

  it('forgets a key problem after a success sent with the key, but not after an activation', async () => {
    useDeviceStore.setState({ deviceKey: 'secret-key', keyProblem: 'refused' });
    answer(200);
    await apiClient.post('/api/kiosk/activate', {});
    expect(useDeviceStore.getState().keyProblem).toBe('refused');
    await apiClient.get('/api/kiosk/co-1/employees');
    expect(useDeviceStore.getState().keyProblem).toBeNull();
  });

  it('keeps the key as soon as the code is accepted, before a site is chosen', async () => {
    useDeviceStore.setState({ companyId: '', locationId: 0, isEnrolled: false });
    await useDeviceStore.getState().saveActivation({ companyId: 'co-1', deviceKey: 'new-key' });
    expect(saveEnrollment).toHaveBeenCalledWith({ companyId: 'co-1', locationId: 0, locationName: '', kioskDeviceId: '', deviceKey: 'new-key' });
    expect(useDeviceStore.getState().isEnrolled).toBe(false);

    (loadEnrollment as jest.Mock).mockResolvedValue({ companyId: 'co-1', locationId: 0, locationName: '', kioskDeviceId: '', deviceKey: 'new-key' });
    useDeviceStore.setState({ deviceKey: undefined, companyId: '', isEnrolled: false });
    await useDeviceStore.getState().loadFromStorage();
    expect(useDeviceStore.getState()).toMatchObject({ isEnrolled: false, companyId: 'co-1', deviceKey: 'new-key' });
  });

  it('keeps a refused punch in the queue, to send after a new activation', () => {
    expect(isPermanentError({ response: { status: 401, data: { code: 'kiosk_key_refused' } } })).toBe(false);
    expect(isPermanentError({ response: { status: 401, data: {} } })).toBe(true);
  });

  it('survives a change of location', async () => {
    useDeviceStore.setState({ deviceKey: 'secret-key' });
    await useDeviceStore.getState().enroll({ ...ENROLLMENT, locationId: 4 });
    expect(useDeviceStore.getState().deviceKey).toBe('secret-key');
  });

  it('is forgotten when the device is reset', async () => {
    useDeviceStore.setState({ deviceKey: 'secret-key', keyProblem: 'refused' });
    await useDeviceStore.getState().resetDevice();
    expect(useDeviceStore.getState().deviceKey).toBeUndefined();
    expect(useDeviceStore.getState().keyProblem).toBeNull();
  });

  it('says when the saved enrollment has been read, also when there is none', async () => {
    useDeviceStore.setState({ isLoaded: false });
    (loadEnrollment as jest.Mock).mockResolvedValue(null);
    await useDeviceStore.getState().loadFromStorage();
    expect(useDeviceStore.getState().isLoaded).toBe(true);
  });
});
