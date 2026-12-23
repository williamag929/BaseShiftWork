jest.mock('../api-client', () => ({ apiClient: { get: jest.fn(), put: jest.fn() } }));
import { apiClient } from '../api-client';
import { planningService } from '../planning.service';
import { scheduleService } from '../schedule.service';

const get = apiClient.get as jest.Mock;
const put = apiClient.put as jest.Mock;
beforeEach(() => jest.clearAllMocks());

it('takes the site out of what the search answers', async () => {
  get.mockResolvedValue([{ scheduleId: 1, description: 'Bring gloves', location: { locationId: 4, name: '1633 Broadway' } }]);
  const [shift] = await scheduleService.getPersonShifts('c', 7, 'a', 'b');
  expect(shift).toMatchObject({ locationId: 4, locationName: '1633 Broadway', notes: 'Bring gloves' });
});

it('publishes with every field the schedule has, and only a draft', async () => {
  get.mockResolvedValueOnce({ scheduleId: 1, status: 'unpublished', crewId: 'k', areaId: 3 });
  await planningService.update('c', 1, { publish: true });
  expect(put).toHaveBeenCalledWith('/api/companies/c/schedules/1', { scheduleId: 1, status: 'published', crewId: 'k', areaId: 3 }, { params: { acceptWarnings: false, tell: true } });
  get.mockResolvedValueOnce({ scheduleId: 2, status: 'published' });
  await planningService.update('c', 2, { publish: true });
  expect(put).toHaveBeenCalledTimes(1);
});
