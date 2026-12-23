jest.mock('@/utils/storage', () => ({ saveEnrollment: jest.fn(), loadEnrollment: jest.fn(), clearEnrollment: jest.fn() }));
jest.mock('@/utils/localStore', () => ({ getJson: jest.fn(), setJson: jest.fn() }));
jest.mock('expo-crypto', () => ({ randomUUID: () => 'id-1' }));
jest.mock('../kiosk.service', () => ({ kioskService: { clock: jest.fn(async () => ({})), uploadPhoto: jest.fn() } }));

import { getJson } from '@/utils/localStore';
import { useDeviceStore } from '@/store/deviceStore';
import { kioskService } from '../kiosk.service';
import { startOutboxWorker } from '../outbox';

const saved = {
  eventLogId: 'e1', companyId: 'co-1', personId: 7, eventType: 'ClockIn', kioskDevice: 'tab',
  eventDate: '2026-12-23T08:00:00.000Z', status: 'pending', photoAttempts: 0, attempts: 0,
  holdUntil: 0, nextAttemptAt: 0, createdAt: 0,
};

describe('outbox worker', () => {
  beforeEach(() => {
    jest.useFakeTimers();
    jest.clearAllMocks();
    (getJson as jest.Mock).mockResolvedValue([saved]);
  });
  afterEach(() => jest.useRealTimers());

  it('waits for the saved key, and while the server turns the tablet away', async () => {
    useDeviceStore.setState({ companyId: '', isLoaded: false, keyProblem: null });
    const stop = startOutboxWorker();
    await jest.advanceTimersByTimeAsync(11_000);
    expect(kioskService.clock).not.toHaveBeenCalled();

    useDeviceStore.setState({ companyId: 'co-1', isLoaded: true, keyProblem: 'required' });
    await jest.advanceTimersByTimeAsync(11_000);
    expect(kioskService.clock).not.toHaveBeenCalled();

    useDeviceStore.setState({ keyProblem: null });
    await jest.advanceTimersByTimeAsync(6_000);
    expect(kioskService.clock).toHaveBeenCalledTimes(1);
    stop();
  });
});
