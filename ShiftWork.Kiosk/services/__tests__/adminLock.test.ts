import { AppState, type AppStateStatus } from 'react-native';
import { watchAdminIdle } from '../adminLock';

describe('watchAdminIdle', () => {
  let onAppState: (state: AppStateStatus) => void;
  const remove = jest.fn();

  beforeEach(() => {
    jest.useFakeTimers();
    remove.mockClear();
    jest.spyOn(AppState, 'addEventListener').mockImplementation((_type, handler) => {
      onAppState = handler;
      return { remove };
    });
  });
  afterEach(() => jest.useRealTimers());

  it('locks after a minute without a touch', () => {
    const lock = jest.fn();
    watchAdminIdle(lock);

    jest.advanceTimersByTime(59_999);
    expect(lock).not.toHaveBeenCalled();
    jest.advanceTimersByTime(1);
    expect(lock).toHaveBeenCalledTimes(1);
  });

  it('starts the minute again at each touch', () => {
    const lock = jest.fn();
    const watch = watchAdminIdle(lock);

    jest.advanceTimersByTime(50_000);
    watch.touched();
    jest.advanceTimersByTime(50_000);

    expect(lock).not.toHaveBeenCalled();
  });

  it('locks as soon as the app goes to the background', () => {
    const lock = jest.fn();
    watchAdminIdle(lock);

    onAppState('active');
    expect(lock).not.toHaveBeenCalled();
    onAppState('background');
    expect(lock).toHaveBeenCalledTimes(1);
  });

  it('does nothing once stopped', () => {
    const lock = jest.fn();
    watchAdminIdle(lock).stop();

    jest.advanceTimersByTime(120_000);

    expect(lock).not.toHaveBeenCalled();
    expect(remove).toHaveBeenCalled();
  });
});
