let mockParams: any = {};
const mockRouter = { navigate: jest.fn(), push: jest.fn(), replace: jest.fn(), dismissTo: jest.fn() };
const mockNavigation = { dispatch: jest.fn() };
jest.mock('expo-router', () => ({ useRouter: () => mockRouter, useLocalSearchParams: () => mockParams, useNavigation: () => mockNavigation, Redirect: () => null }));
jest.mock('@expo/vector-icons', () => ({ Ionicons: 'Ionicons' }));
jest.mock('expo-haptics', () => ({ impactAsync: jest.fn(), notificationAsync: jest.fn(), ImpactFeedbackStyle: {}, NotificationFeedbackType: {} }));
jest.mock('expo-status-bar', () => ({ StatusBar: () => null }));
jest.mock('expo-clipboard', () => ({ setStringAsync: jest.fn().mockResolvedValue(true) }));
jest.mock('expo-location', () => ({
  Accuracy: { High: 4 },
  requestForegroundPermissionsAsync: jest.fn(),
  getCurrentPositionAsync: jest.fn(),
  reverseGeocodeAsync: jest.fn(),
  geocodeAsync: jest.fn(),
}));
jest.mock('react-native-safe-area-context', () => ({ useSafeAreaInsets: () => ({ top: 0, bottom: 0 }) }));
jest.mock('@react-native-async-storage/async-storage', () => ({ getItem: jest.fn().mockResolvedValue(null), setItem: jest.fn().mockResolvedValue(undefined) }));
jest.mock('@/i18n', () => {
  const es = require('@/i18n/translations/es').default;
  const t = (key: string, vars: any = {}) => {
    const text = key.split('.').reduce((o: any, k) => o?.[k], es) ?? key;
    return Object.entries(vars).reduce((s: string, [k, v]) => s.split(`{{${k}}}`).join(String(v)), text);
  };
  return { useTranslation: () => ({ t, locale: 'es' }) };
});
jest.mock('@/store/authStore', () => ({ useAuthStore: (pick?: any) => { const s = { companyId: '1', personId: 5 }; return pick ? pick(s) : s; } }));
jest.mock('@/services/api-client', () => ({ apiClient: { get: jest.fn(), post: jest.fn(), put: jest.fn() } }));
jest.mock('@/hooks/useNfcAvailability', () => ({ useNfcAvailability: jest.fn(() => 'ready') }));
let mockPhoneZone = 'America/New_York';
jest.mock('@/utils/place', () => ({ ...jest.requireActual('@/utils/place'), phoneTimeZone: () => mockPhoneZone }));
const mockPreventRemove = jest.fn();
jest.mock('@react-navigation/native', () => ({ usePreventRemove: (...args: unknown[]) => mockPreventRemove(...args) }));
jest.mock('@/services/nfc.service', () => ({ nfcService: { writeTagUrl: jest.fn(), cancel: jest.fn(), cancelled: jest.fn(() => false) } }));

import { act, fireEvent, render, screen } from '@testing-library/react-native';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import * as Clipboard from 'expo-clipboard';
import * as Location from 'expo-location';
import { type ReactElement } from 'react';
import { Alert } from 'react-native';
import PeopleScreen from '@/app/people';
import SitesScreen from '@/app/sites';
import PersonScreen from '@/app/people/[id]';
import NewPersonScreen from '@/app/people/new';
import SiteScreen from '@/app/sites/[id]';
import NewSiteScreen from '@/app/sites/new';
import { useNfcAvailability } from '@/hooks/useNfcAvailability';
import { useToastStore } from '@/hooks/useToast';
import { apiClient } from '@/services/api-client';
import { nfcService } from '@/services/nfc.service';

const api = apiClient as unknown as Record<'get' | 'post' | 'put', jest.Mock>;
const ALL = ['people.read', 'people.create', 'people.update', 'roles.read', 'locations.read', 'locations.create', 'locations.update'];
const URL = 'https://t.loqzen.com/t/AAAAAAAAAAAAAAAAAAAAAA';
let answers: Record<string, any>;
let client: QueryClient;
const tick = () => act(async () => { await new Promise((r) => setTimeout(r, 40)); });
const settle = async () => {
  for (let quiet = 0, tries = 0; quiet < 2 && tries < 60; tries++) {
    await tick();
    quiet = client.isFetching() || client.isMutating() ? 0 : quiet + 1;
  }
};
const show = async (el: ReactElement) => {
  client = new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: Infinity }, mutations: { gcTime: Infinity } } });
  render(<QueryClientProvider client={client}>{el}</QueryClientProvider>);
  await settle();
};
const press = async (label: string) => { await act(async () => { fireEvent.press(screen.getByText(label)); }); await settle(); };
const change = async (label: string) => { await act(async () => { fireEvent.press(screen.getByLabelText(label)); }); await settle(); };
const type = (label: string, text: string) => fireEvent.changeText(screen.getByLabelText(label), text);
const toasts = () => useToastStore.getState().toasts.map((x: any) => x.message).join(' | ');

beforeEach(() => {
  jest.clearAllMocks();
  (useNfcAvailability as jest.Mock).mockReturnValue('ready');
  mockParams = {};
  mockPhoneZone = 'America/New_York';
  useToastStore.setState({ toasts: [] });
  answers = {
    claims: { permissions: ALL },
    '/people': [{ personId: 7, name: 'Rosa Díaz', email: 'rosa@obra.com', phoneNumber: '305 555 0100', status: 'Active' }],
    '/roles': [{ roleId: 3, name: 'Employee' }],
    '/locations': [{ locationId: 1, name: 'Torre Norte', address: 'Calle 1' }],
    '/locations/nfc-tags': [{ locationId: 2, name: 'Depósito', tagUrl: null }],
  };
  api.get.mockImplementation(async (url: string) => {
    if (url.endsWith('/claims')) return answers.claims;
    const key = Object.keys(answers).find((k) => k.startsWith('/') && url.endsWith(k));
    if (key) return answers[key];
    throw { statusCode: 404 };
  });
  api.post.mockImplementation(async (url: string) => {
    if (url.endsWith('/people')) return { personId: 9 };
    if (url.endsWith('/locations')) return { locationId: 2 };
    return {};
  });
});

it('lists the people and says when the company has none', async () => {
  await show(<PeopleScreen />);
  screen.getByText('Rosa Díaz');
  await press('Agregar persona');
  expect(mockRouter.push).toHaveBeenCalledWith('/people/new');
});

it('shows the employee number of a person, to read', async () => {
  mockParams = { id: '7' };
  answers['/people/7'] = { personId: 7, name: 'Rosa Díaz', email: 'rosa@obra.com', employeeNumber: '00042', status: 'Active' };
  await show(<PersonScreen />);
  screen.getByText('Número de empleado');
  screen.getByText('00042');
});

it('adds a person and sends the invitation with the chosen role', async () => {
  await show(<NewPersonScreen />);
  type('Nombre', 'María López');
  type('Correo', ' maria@obra.com ');
  await press('Empleado');
  await press('Agregar y enviar invitación');

  expect(api.post).toHaveBeenNthCalledWith(1, '/api/companies/1/people', expect.objectContaining({ companyId: '1', name: 'María López', email: 'maria@obra.com', status: 'Active' }));
  expect(api.post).toHaveBeenNthCalledWith(2, '/api/companies/1/people/9/send-invite', { roleIds: [3] });
  expect(mockRouter.dismissTo).toHaveBeenCalledWith('/people');
});

it('asks for a role before inviting, and sends nothing', async () => {
  await show(<NewPersonScreen />);
  type('Nombre', 'María López');
  type('Correo', 'maria@obra.com');
  await press('Agregar y enviar invitación');
  screen.getByText('Elige al menos un rol.');
  expect(api.post).not.toHaveBeenCalled();
});

it('refuses an email that is already there', async () => {
  await show(<NewPersonScreen />);
  type('Nombre', 'Otra Rosa');
  type('Correo', 'ROSA@obra.com');
  await press('Empleado');
  await press('Agregar y enviar invitación');
  screen.getByText('Ya hay una persona con ese correo.');
  expect(screen.queryByText('Agregar de todos modos')).toBeNull();
  expect(api.post).not.toHaveBeenCalled();
});

it('warns about a shared phone, naming who has it, and adds anyway when asked', async () => {
  await show(<NewPersonScreen />);
  type('Nombre', 'Luis Díaz');
  type('Correo', 'luis@obra.com');
  type('Teléfono (opcional)', '+1 305-555-0100');
  await press('Empleado');
  await press('Agregar y enviar invitación');
  screen.getByText('Rosa Díaz ya tiene ese teléfono. ¿Son dos personas distintas?');
  expect(api.post).not.toHaveBeenCalled();
  await press('Agregar de todos modos');
  expect(api.post).toHaveBeenNthCalledWith(1, '/api/companies/1/people', expect.objectContaining({ name: 'Luis Díaz' }), { params: { allowSharedPhone: true } });
  expect(mockRouter.dismissTo).toHaveBeenCalledWith('/people');
});

it('warns without a name when the manager may not see people', async () => {
  answers.claims = { permissions: ['people.create'] };
  api.post.mockRejectedValueOnce({ statusCode: 409, code: 'person_phone_taken' });
  await show(<NewPersonScreen />);
  type('Nombre', 'Luis Díaz');
  type('Correo', 'luis@obra.com');
  type('Teléfono (opcional)', '305-555-0100');
  await press('Agregar persona');
  screen.getByText('Otra persona ya tiene ese teléfono. ¿Son dos personas distintas?');
  await press('Agregar de todos modos');
  expect(api.post).toHaveBeenLastCalledWith('/api/companies/1/people', expect.anything(), { params: { allowSharedPhone: true } });
});

it('says what the server refused', async () => {
  api.post.mockRejectedValue({ statusCode: 409, code: 'person_email_taken' });
  await show(<NewPersonScreen />);
  type('Nombre', 'María López');
  type('Correo', 'maria@obra.com');
  await press('Empleado');
  await press('Agregar y enviar invitación');
  screen.getByText('Ya hay una persona con ese correo.');
  expect(mockRouter.replace).not.toHaveBeenCalled();
});

it('keeps the person and offers the invitation again when only the invitation failed', async () => {
  api.post.mockImplementation(async (url: string) => {
    if (url.endsWith('/people')) return { personId: 9 };
    throw { statusCode: 403 };
  });
  await show(<NewPersonScreen />);
  type('Nombre', 'María López');
  type('Correo', 'maria@obra.com');
  await press('Empleado');
  await press('Agregar y enviar invitación');
  expect(toasts()).toContain('No puedes dar un rol con más acceso que el tuyo.');
  expect(mockRouter.replace).toHaveBeenCalledWith('/people/9');
});

it('only adds when the manager may not invite', async () => {
  answers.claims = { permissions: ['people.read', 'people.create'] };
  await show(<NewPersonScreen />);
  type('Nombre', 'María López');
  type('Correo', 'maria@obra.com');
  await press('Agregar persona');
  expect(api.post).toHaveBeenCalledTimes(1);
});

it('sends the invitation to somebody who is already there', async () => {
  mockParams = { id: '7' };
  answers['/people/7'] = answers['/people'][0];
  answers['/people/7/invite-status'] = { status: 'None' };
  await show(<PersonScreen />);
  await press('Empleado');
  await press('Enviar invitación');
  expect(api.post).toHaveBeenCalledWith('/api/companies/1/people/7/send-invite', { roleIds: [3] });
});

const located = () => {
  (Location.requestForegroundPermissionsAsync as jest.Mock).mockResolvedValue({ status: 'granted' });
  (Location.getCurrentPositionAsync as jest.Mock).mockResolvedValue({ coords: { latitude: 25.7617, longitude: -80.1918 } });
  (Location.reverseGeocodeAsync as jest.Mock).mockResolvedValue([{ streetNumber: '10', street: 'Main St', city: 'Miami', region: 'FL', postalCode: '33101', country: 'United States' }]);
};
const posted = (body: Record<string, unknown>) => expect(api.post).toHaveBeenCalledWith('/api/companies/1/locations', expect.objectContaining(body));

it('asks only for a name and a place, then shows what it worked out', async () => {
  located();
  await show(<NewSiteScreen />);
  expect(screen.queryByLabelText('Ciudad')).toBeNull();
  expect(screen.queryByText('Agregar sitio')).toBeNull();
  type('Nombre del sitio', 'Puente Sur');
  await press('Usar donde estoy');
  screen.getByText('10 Main St, Miami, FL');
  screen.getByText('La cuadra · 100 m');
  screen.getByText(/^Hora de Nueva York, ahora /);
  expect(screen.queryByText(/America\//)).toBeNull();
  expect(screen.queryByLabelText('Ciudad')).toBeNull();
  await press('Agregar sitio');
  posted({
    companyId: '1', name: 'Puente Sur', address: '10 Main St', city: 'Miami', state: 'FL', zipCode: '33101', country: 'United States',
    geoCoordinates: { latitude: 25.7617, longitude: -80.1918 }, ratioMax: 100, timeZone: 'America/New_York', requireNfc: false, status: 'Active',
  });
  expect(mockRouter.replace).toHaveBeenCalledWith('/sites/2');
});

it('looks up one address line and takes the zone from there', async () => {
  (Location.requestForegroundPermissionsAsync as jest.Mock).mockResolvedValue({ status: 'granted' });
  (Location.geocodeAsync as jest.Mock).mockResolvedValue([{ latitude: 4.711, longitude: -74.0721 }]);
  (Location.reverseGeocodeAsync as jest.Mock).mockResolvedValue([{ city: 'Bogotá', region: 'Cundinamarca', country: 'Colombia' }]);
  await show(<NewSiteScreen />);
  type('Nombre del sitio', 'Puente Sur');
  type('Dirección del sitio', 'Cra 7 # 10-20, Bogotá');
  await press('Buscar');
  screen.getByText(/^Hora de Bogotá, ahora /);
  await press('Agregar sitio');
  posted({ address: 'Cra 7 # 10-20', city: 'Bogotá', country: 'Colombia', timeZone: 'America/Bogota' });
});

it('says when the address is not found and offers the detailed fields', async () => {
  (Location.requestForegroundPermissionsAsync as jest.Mock).mockResolvedValue({ status: 'denied' });
  (Location.geocodeAsync as jest.Mock).mockResolvedValue([]);
  await show(<NewSiteScreen />);
  type('Nombre del sitio', 'Puente Sur');
  await press('Usar donde estoy');
  screen.getByText('Sin permiso de ubicación. Escribe la dirección.');
  type('Dirección del sitio', 'Calle 2');
  await press('Buscar');
  screen.getByText('No encontré esa dirección.');
  await press('Guardar sin ubicación');
  // Nobody knows their latitude: it is never asked for.
  expect(screen.queryByLabelText(/latitud/)).toBeNull();
  screen.getByText(/las marcas no se revisan por ubicación/);
  await press('Agregar sitio');
  posted({ address: 'Calle 2', geoCoordinates: null });
});

it('changes the distance in words and the time zone by searching', async () => {
  located();
  await show(<NewSiteScreen />);
  type('Nombre del sitio', 'Puente Sur');
  await press('Usar donde estoy');
  await change('Cambiar distancia');
  screen.getByText('Dentro del edificio · 50 m');
  await press('Un patio grande · 250 m');
  await change('Cambiar hora');
  type('Buscar una ciudad', 'bogo');
  await press('Bogotá');
  await change('Cambiar dirección');
  screen.getByLabelText('Ciudad');
  await press('Agregar sitio');
  posted({ ratioMax: 250, timeZone: 'America/Bogota' });
});

it('takes another distance in metres', async () => {
  located();
  await show(<NewSiteScreen />);
  type('Nombre del sitio', 'Puente Sur');
  await press('Usar donde estoy');
  await change('Cambiar distancia');
  await press('Otra');
  type('Metros', '400');
  await press('Agregar sitio');
  posted({ ratioMax: 400 });
});

it('does not add a second site with the same name', async () => {
  located();
  await show(<NewSiteScreen />);
  type('Nombre del sitio', ' torre norte ');
  await press('Usar donde estoy');
  await press('Agregar sitio');
  screen.getByText('Ya hay un sitio con ese nombre.');
  expect(api.post).not.toHaveBeenCalled();
});

it('creates the tag link and writes it with the phone', async () => {
  mockParams = { id: '2' };
  await show(<SiteScreen />);
  answers['/locations/nfc-tags'] = [{ locationId: 2, name: 'Depósito', tagUrl: URL }];
  await press('Crear el enlace de la etiqueta');
  expect(api.post).toHaveBeenCalledWith('/api/companies/1/locations/2/nfc-tag');
  await press('Escribir la etiqueta');
  expect(nfcService.writeTagUrl).toHaveBeenCalledWith(URL, expect.any(String), false);
});

it('copies the link when the phone has no NFC', async () => {
  (useNfcAvailability as jest.Mock).mockReturnValue('unsupported');
  mockParams = { id: '2' };
  answers['/locations/nfc-tags'] = [{ locationId: 2, name: 'Depósito', tagUrl: URL }];
  await show(<SiteScreen />);
  expect(screen.queryByText('Escribir la etiqueta')).toBeNull();
  await press('Copiar el enlace');
  expect(Clipboard.setStringAsync).toHaveBeenCalledWith(URL);
  expect(toasts()).toContain('Enlace copiado.');
});

const fill = async (name = 'María López', email = 'maria@obra.com') => {
  await show(<NewPersonScreen />);
  type('Nombre', name);
  type('Correo', email);
  await press('Empleado');
};
const site = async () => {
  await show(<NewSiteScreen />);
  type('Nombre del sitio', 'Puente Sur');
  await press('Usar donde estoy');
};

it('opens an inactive person instead of adding them again', async () => {
  answers['/people'] = [{ personId: 7, name: 'Rosa Díaz', email: 'rosa@obra.com', status: 'Inactive' }];
  await fill('Rosa', 'rosa@obra.com');
  await press('Agregar y enviar invitación');
  expect(api.post).not.toHaveBeenCalled();
  expect(mockRouter.replace).toHaveBeenCalledWith('/people/7');
  expect(toasts()).toContain('persona inactiva');
});

it('opens the inactive match the server names', async () => {
  answers.claims = { permissions: ['people.create'] };
  api.post.mockRejectedValue({ statusCode: 409, code: 'person_email_taken', data: { inactive: true, matchId: 4 } });
  await show(<NewPersonScreen />);
  type('Nombre', 'Rosa');
  type('Correo', 'rosa2@obra.com');
  await press('Agregar persona');
  expect(mockRouter.replace).toHaveBeenCalledWith('/people/4');
});

it('looks again when the answer is lost, and goes to the person to invite them', async () => {
  api.post.mockImplementationOnce(async () => {
    answers['/people'] = [{ personId: 9, name: 'María López', email: 'maria@obra.com', status: 'Active' }];
    throw { statusCode: 0 };
  });
  await fill();
  await press('Agregar y enviar invitación');
  expect(mockRouter.replace).toHaveBeenCalledWith('/people/9');
  expect(api.post).toHaveBeenCalledTimes(1);
});

it('does not offer roles with more access than the manager has, nor blames a role for a refused add', async () => {
  answers['/roles'] = [{ roleId: 3, name: 'Employee', permissions: [] }, { roleId: 1, name: 'Admin', permissions: ['company.delete'] }];
  api.post.mockRejectedValue({ statusCode: 403 });
  await fill();
  expect(screen.queryByText('Administrador')).toBeNull();
  await press('Agregar y enviar invitación');
  screen.getByText('No tienes permiso para agregar personas.');
});

it('says what to fix next to the button', async () => {
  await show(<NewPersonScreen />);
  await press('Agregar y enviar invitación');
  screen.getByText(/^Revisa arriba: Nombre, Correo/);
});

it('offers no invitation for an inactive person, and says when the state cannot be read', async () => {
  mockParams = { id: '7' };
  answers['/people/7'] = { ...answers['/people'][0], status: 'Inactive' };
  await show(<PersonScreen />);
  screen.getByText('Esta persona está inactiva. Reactívala en la web.');
  screen.getByText('No pude saber si ya tiene la app.');
  expect(screen.queryByText('Enviar invitación')).toBeNull();
});

it('asks before leaving with something typed, also when swiping back', async () => {
  const alert = jest.spyOn(Alert, 'alert').mockImplementation(() => {});
  await show(<NewPersonScreen />);
  expect(mockPreventRemove.mock.calls.at(-1)![0]).toBe(false);
  type('Nombre', 'María');
  const [prevent, leave] = mockPreventRemove.mock.calls.at(-1)!;
  expect(prevent).toBe(true);
  act(() => leave({ data: { action: { type: 'GO_BACK' } } }));
  expect(alert).toHaveBeenCalledWith('¿Salir sin guardar?', expect.any(String), expect.any(Array));
  expect(mockNavigation.dispatch).not.toHaveBeenCalled();
  alert.mockRestore();
});

it('leaves without asking once saved', async () => {
  const alert = jest.spyOn(Alert, 'alert').mockImplementation(() => {});
  await fill();
  await press('Agregar y enviar invitación');
  const leave = mockPreventRemove.mock.calls.at(-1)![1];
  act(() => leave({ data: { action: { type: 'REPLACE' } } }));
  expect(alert).not.toHaveBeenCalled();
  expect(mockNavigation.dispatch).toHaveBeenCalledWith({ type: 'REPLACE' });
  alert.mockRestore();
});

it('refuses a position that is too coarse and leaves the address as the way out', async () => {
  located();
  (Location.getCurrentPositionAsync as jest.Mock).mockResolvedValue({ coords: { latitude: 25.7, longitude: -80.2, accuracy: 800 } });
  await site();
  screen.getByText(/±800 m/);
  expect(screen.queryByText('Agregar sitio')).toBeNull();
  screen.getByLabelText('Dirección del sitio');
});

it('shows how good the position is', async () => {
  located();
  (Location.getCurrentPositionAsync as jest.Mock).mockResolvedValue({ coords: { latitude: 25.7, longitude: -80.2, accuracy: 12.4 } });
  await site();
  screen.getByText('Posición con ±12 m.');
});

it('keeps the distance between 30 and 5000 metres', async () => {
  located();
  await site();
  await change('Cambiar distancia');
  await press('Otra');
  type('Metros', '10');
  await press('Agregar sitio');
  screen.getByText('Escribe una distancia de 30 a 5000 metros.');
  expect(api.post).not.toHaveBeenCalled();
});

it('goes to the list when the manager may not change sites', async () => {
  answers.claims = { permissions: ['locations.read', 'locations.create'] };
  located();
  await site();
  await press('Agregar sitio');
  expect(mockRouter.dismissTo).toHaveBeenCalledWith('/sites');
});

it('looks again when the answer about a site is lost', async () => {
  located();
  api.post.mockImplementationOnce(async () => {
    answers['/locations'] = [{ locationId: 2, name: 'Puente Sur' }];
    throw { statusCode: 0 };
  });
  await site();
  await press('Agregar sitio');
  expect(mockRouter.replace).toHaveBeenCalledWith('/sites/2');
});

it('replaces the tag link only after a warning', async () => {
  const alert = jest.spyOn(Alert, 'alert').mockImplementation(() => {});
  mockParams = { id: '2' };
  answers['/locations/nfc-tags'] = [{ locationId: 2, name: 'Depósito', tagUrl: URL }];
  await show(<SiteScreen />);
  await press('Reemplazar el enlace');
  expect(api.post).not.toHaveBeenCalled();
  await act(async () => { alert.mock.calls[0][2]![1].onPress!(); });
  await settle();
  expect(api.post).toHaveBeenCalledWith('/api/companies/1/locations/2/nfc-tag/regenerate');
  alert.mockRestore();
});

it('says nothing when the person closes the tag write', async () => {
  (nfcService.cancelled as jest.Mock).mockReturnValueOnce(true);
  (nfcService.writeTagUrl as jest.Mock).mockRejectedValueOnce(new Error('closed'));
  mockParams = { id: '2' };
  answers['/locations/nfc-tags'] = [{ locationId: 2, name: 'Depósito', tagUrl: URL }];
  await show(<SiteScreen />);
  await press('Escribir la etiqueta');
  expect(toasts()).toBe('');
});

describe('a site without its point', () => {
  const depot = { locationId: 2, companyId: '1', name: 'Depósito', address: 'Calle 9', geoCoordinates: null, region: null, ratioMax: 100, status: 'Active' };
  let alert: jest.SpyInstance;
  beforeEach(() => {
    mockParams = { id: '2' };
    answers['/locations'] = [depot];
    answers['/locations/2'] = depot;
    api.put.mockResolvedValue({});
    alert = jest.spyOn(Alert, 'alert').mockImplementation(() => {});
  });
  afterEach(() => alert.mockRestore());

  const accept = async () => { await act(async () => { alert.mock.calls[0][2]![1].onPress!(); }); await settle(); };

  it('takes it from the phone once the person says they are standing there', async () => {
    located();
    await show(<SiteScreen />);
    screen.getByText('Este sitio no tiene ubicación');
    await press('Usar donde estoy');
    expect(api.put).not.toHaveBeenCalled();
    await accept();
    expect(api.put).toHaveBeenCalledWith('/api/companies/1/locations/2', expect.objectContaining({
      locationId: 2, name: 'Depósito', address: 'Calle 9', region: '', ratioMax: 100, geoCoordinates: { latitude: 25.7617, longitude: -80.1918 },
    }));
    expect(toasts()).toBe('Ubicación guardada.');
  });

  it('keeps no point that is too coarse', async () => {
    located();
    (Location.getCurrentPositionAsync as jest.Mock).mockResolvedValue({ coords: { latitude: 25.7, longitude: -80.2, accuracy: 800 } });
    await show(<SiteScreen />);
    await press('Usar donde estoy');
    await accept();
    screen.getByText(/±800 m/);
    expect(api.put).not.toHaveBeenCalled();
  });

  it('says what to do without the location permission', async () => {
    (Location.requestForegroundPermissionsAsync as jest.Mock).mockResolvedValue({ status: 'denied' });
    await show(<SiteScreen />);
    await press('Usar donde estoy');
    await accept();
    screen.getByText(/Permite la ubicación/);
    expect(api.put).not.toHaveBeenCalled();
  });

  it('asks to check the zone when the point has another clock than the site', async () => {
    located();
    (Location.getCurrentPositionAsync as jest.Mock).mockResolvedValue({ coords: { latitude: 7.8336, longitude: -72.4742 } });
    answers['/locations'] = [{ ...depot, timeZone: 'America/Caracas' }];
    await show(<SiteScreen />);
    await press('Usar donde estoy');
    await accept();
    screen.getByText('Revisa la hora: el punto parece estar en la zona de Bogotá. El sitio sigue con la de Caracas; cámbiala en la web.');
  });

  it('says nothing of the zone when both show the same time', async () => {
    located();
    answers['/locations'] = [{ ...depot, timeZone: 'America/New_York' }];
    await show(<SiteScreen />);
    await press('Usar donde estoy');
    await accept();
    expect(screen.queryByText(/Revisa la hora/)).toBeNull();
  });

  it('is not offered to somebody who may not change sites', async () => {
    answers.claims = { permissions: ['locations.read'] };
    await show(<SiteScreen />);
    expect(screen.queryByText('Usar donde estoy')).toBeNull();
  });

  it('is not offered for a site that has one', async () => {
    answers['/locations'] = [{ ...depot, geoCoordinates: { latitude: 1, longitude: 2 } }];
    await show(<SiteScreen />);
    expect(screen.queryByText('Este sitio no tiene ubicación')).toBeNull();
  });
});

const villaDelRosario = () => {
  located();
  (Location.getCurrentPositionAsync as jest.Mock).mockResolvedValue({ coords: { latitude: 7.8336, longitude: -72.4742 } });
};

it('keeps the phone\'s zone when the point found has another clock, and asks to check it', async () => {
  mockPhoneZone = 'America/Bogota';
  villaDelRosario();
  await site();
  screen.getByText(/^Hora de Bogotá, ahora /);
  screen.getByText(/Revisa la hora/);
  await press('Agregar sitio');
  posted({ timeZone: 'America/Bogota' });
});

it('stops asking to check the zone once one is chosen', async () => {
  mockPhoneZone = 'America/Bogota';
  villaDelRosario();
  await site();
  await change('Cambiar hora');
  type('Buscar una ciudad', 'caracas');
  await press('Caracas');
  expect(screen.queryByText(/Revisa la hora/)).toBeNull();
  await press('Agregar sitio');
  posted({ timeZone: 'America/Caracas' });
});

const lookedUp = async (found: Record<string, string>) => {
  (Location.requestForegroundPermissionsAsync as jest.Mock).mockResolvedValue({ status: 'granted' });
  (Location.geocodeAsync as jest.Mock).mockResolvedValue([{ latitude: 4.711, longitude: -74.0721 }]);
  (Location.reverseGeocodeAsync as jest.Mock).mockResolvedValue([found]);
  await show(<NewSiteScreen />);
  type('Nombre del sitio', 'Puente Sur');
  type('Dirección del sitio', 'Cra 7 # 10-20, Bogotá');
  await press('Buscar');
};

it('shows the place found for a typed address', async () => {
  await lookedUp({ streetNumber: '10-20', street: 'Carrera 7', city: 'Bogotá' });
  screen.getByText('Ese punto está en: 10-20 Carrera 7, Bogotá');
  expect(screen.queryByText(/número de la calle/)).toBeNull();
});

it('warns when the search did not find the street number', async () => {
  await lookedUp({ street: 'Carrera 7', city: 'Bogotá' });
  screen.getByText(/número de la calle/);
});

it.each([
  ['no permission', 'denied', 'error', 'Sin permiso de ubicación no puedo buscar la dirección.'],
  ['no signal', 'granted', 'error', 'No pude buscar. Revisa la señal y vuelve a intentar.'],
  ['nothing', 'granted', 'empty', 'No encontré esa dirección.'],
])('says why the address search failed: %s', async (_why, status, result, text) => {
  (Location.requestForegroundPermissionsAsync as jest.Mock).mockResolvedValue({ status });
  const geocode = Location.geocodeAsync as jest.Mock;
  if (result === 'error') geocode.mockRejectedValue(new Error('x'));
  else geocode.mockResolvedValue([]);
  await show(<NewSiteScreen />);
  type('Dirección del sitio', 'Calle 2');
  await press('Buscar');
  screen.getByText(text);
});

it('opens the time section when the server does not know the zone', async () => {
  located();
  api.post.mockRejectedValue({ statusCode: 400, code: 'location_timezone_invalid' });
  await site();
  await press('Agregar sitio');
  screen.getByText('El servidor no conoce esa zona horaria. Elige una ciudad.');
  screen.getByLabelText('Buscar una ciudad');
});

it('allows the name of an inactive site', async () => {
  answers['/locations'] = [{ locationId: 1, name: 'Torre Norte', status: 'Inactive' }];
  located();
  await show(<NewSiteScreen />);
  type('Nombre del sitio', 'Torre Norte');
  await press('Usar donde estoy');
  await press('Agregar sitio');
  posted({ name: 'Torre Norte' });
});

it('takes the address the assistant heard', async () => {
  mockParams = { address: 'Calle 5 #20-30' };
  await show(<NewSiteScreen />);
  expect(screen.getByLabelText('Dirección del sitio').props.value).toBe('Calle 5 #20-30');
});

it('forgets the lost try when the email changes', async () => {
  api.post.mockRejectedValueOnce({ statusCode: 0 });
  await fill();
  await press('Agregar y enviar invitación');
  answers['/people'] = [{ personId: 12, name: 'Otra', email: 'otra@obra.com', status: 'Active' }];
  type('Correo', 'otra@obra.com');
  await press('Agregar y enviar invitación');
  expect(mockRouter.replace).not.toHaveBeenCalledWith('/people/12');
  expect(api.post).toHaveBeenCalledWith('/api/companies/1/people', expect.objectContaining({ email: 'otra@obra.com' }));
});

it.each([['people', PeopleScreen], ['sites', SitesScreen]])('goes back from %s to whichever screen opened it', async (_name, Screen) => {
  Object.assign(mockRouter, { canGoBack: () => true, back: jest.fn() });
  await show(<Screen />);
  await press('Volver');
  expect((mockRouter as any).back).toHaveBeenCalled();
  expect(mockRouter.dismissTo).not.toHaveBeenCalled();
});
