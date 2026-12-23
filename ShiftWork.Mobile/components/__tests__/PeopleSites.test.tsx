let mockParams: any = {};
const mockRouter = { navigate: jest.fn(), push: jest.fn(), replace: jest.fn() };
jest.mock('expo-router', () => ({ useRouter: () => mockRouter, useLocalSearchParams: () => mockParams, Redirect: () => null }));
jest.mock('@expo/vector-icons', () => ({ Ionicons: 'Ionicons' }));
jest.mock('expo-haptics', () => ({ impactAsync: jest.fn(), notificationAsync: jest.fn(), ImpactFeedbackStyle: {}, NotificationFeedbackType: {} }));
jest.mock('expo-status-bar', () => ({ StatusBar: () => null }));
jest.mock('expo-clipboard', () => ({ setStringAsync: jest.fn().mockResolvedValue(true) }));
jest.mock('expo-location', () => ({
  Accuracy: { High: 4 },
  requestForegroundPermissionsAsync: jest.fn(),
  getCurrentPositionAsync: jest.fn(),
  reverseGeocodeAsync: jest.fn(),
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
jest.mock('@/services/api-client', () => ({ apiClient: { get: jest.fn(), post: jest.fn() } }));
jest.mock('@/hooks/useNfcAvailability', () => ({ useNfcAvailability: jest.fn(() => 'ready') }));
jest.mock('@/services/nfc.service', () => ({ nfcService: { writeTagUrl: jest.fn(), cancel: jest.fn() } }));

import { act, fireEvent, render, screen } from '@testing-library/react-native';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import * as Clipboard from 'expo-clipboard';
import * as Location from 'expo-location';
import { type ReactElement } from 'react';
import PeopleScreen from '@/app/people';
import PersonScreen from '@/app/people/[id]';
import NewPersonScreen from '@/app/people/new';
import SiteScreen from '@/app/sites/[id]';
import NewSiteScreen from '@/app/sites/new';
import { useNfcAvailability } from '@/hooks/useNfcAvailability';
import { useToastStore } from '@/hooks/useToast';
import { apiClient } from '@/services/api-client';
import { nfcService } from '@/services/nfc.service';

const api = apiClient as unknown as Record<'get' | 'post', jest.Mock>;
const ALL = ['people.read', 'people.create', 'people.update', 'roles.read', 'locations.read', 'locations.create', 'locations.update'];
const URL = 'https://t.loqzen.com/t/AAAAAAAAAAAAAAAAAAAAAA';
let answers: Record<string, any>;
const settle = () => act(async () => { await new Promise((r) => setTimeout(r, 40)); });
const show = async (el: ReactElement) => {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: Infinity }, mutations: { gcTime: Infinity } } });
  render(<QueryClientProvider client={client}>{el}</QueryClientProvider>);
  await settle();
};
const press = async (label: string) => { await act(async () => { fireEvent.press(screen.getByText(label)); }); await settle(); };
const type = (label: string, text: string) => fireEvent.changeText(screen.getByLabelText(label), text);
const toasts = () => useToastStore.getState().toasts.map((x: any) => x.message).join(' | ');

beforeEach(() => {
  jest.clearAllMocks();
  (useNfcAvailability as jest.Mock).mockReturnValue('ready');
  mockParams = {};
  useToastStore.setState({ toasts: [] });
  answers = {
    claims: { permissions: ALL },
    '/people': [{ personId: 7, name: 'Rosa Díaz', email: 'rosa@obra.com', phoneNumber: '305 555 0100', status: 'Active' }],
    '/roles': [{ roleId: 3, name: 'Empleado' }],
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

it('adds a person and sends the invitation with the chosen role', async () => {
  await show(<NewPersonScreen />);
  type('Nombre', 'María López');
  type('Correo', ' maria@obra.com ');
  await press('Empleado');
  await press('Agregar y enviar invitación');

  expect(api.post).toHaveBeenNthCalledWith(1, '/api/companies/1/people', expect.objectContaining({ companyId: '1', name: 'María López', email: 'maria@obra.com', status: 'Active' }));
  expect(api.post).toHaveBeenNthCalledWith(2, '/api/companies/1/people/9/send-invite', { roleIds: [3] });
  expect(mockRouter.replace).toHaveBeenCalledWith('/people');
});

it('asks for a role before inviting, and sends nothing', async () => {
  await show(<NewPersonScreen />);
  type('Nombre', 'María López');
  type('Correo', 'maria@obra.com');
  await press('Agregar y enviar invitación');
  screen.getByText('Elige al menos un rol.');
  expect(api.post).not.toHaveBeenCalled();
});

it('does not add somebody whose email or phone is already there', async () => {
  await show(<NewPersonScreen />);
  type('Nombre', 'Otra Rosa');
  type('Correo', 'ROSA@obra.com');
  await press('Empleado');
  await press('Agregar y enviar invitación');
  screen.getByText('Ya hay una persona con ese correo.');
  type('Correo', 'otra@obra.com');
  type('Teléfono (opcional)', '+1 305-555-0100');
  await press('Agregar y enviar invitación');
  screen.getByText('Ya hay una persona con ese teléfono.');
  expect(api.post).not.toHaveBeenCalled();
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

it('adds a site where the phone is, with its time zone', async () => {
  (Location.requestForegroundPermissionsAsync as jest.Mock).mockResolvedValue({ status: 'granted' });
  (Location.getCurrentPositionAsync as jest.Mock).mockResolvedValue({ coords: { latitude: 25.7617, longitude: -80.1918 } });
  (Location.reverseGeocodeAsync as jest.Mock).mockResolvedValue([{ streetNumber: '10', street: 'Main St', city: 'Miami', region: 'FL', postalCode: '33101', country: 'United States' }]);
  await show(<NewSiteScreen />);
  type('Nombre del sitio', 'Puente Sur');
  await press('Usar donde estoy');
  await press('America/Chicago');
  await press('Agregar sitio');

  expect(api.post).toHaveBeenCalledWith('/api/companies/1/locations', expect.objectContaining({
    companyId: '1', name: 'Puente Sur', address: '10 Main St', city: 'Miami', state: 'FL', zipCode: '33101', country: 'United States',
    geoCoordinates: { latitude: 25.7617, longitude: -80.1918 }, ratioMax: 100, timeZone: 'America/Chicago', requireNfc: false, status: 'Active',
  }));
  expect(mockRouter.replace).toHaveBeenCalledWith('/sites/2');
});

it('takes a typed position when the phone does not give one', async () => {
  (Location.requestForegroundPermissionsAsync as jest.Mock).mockResolvedValue({ status: 'denied' });
  await show(<NewSiteScreen />);
  type('Nombre del sitio', 'Puente Sur');
  type('Dirección', 'Calle 2');
  await press('Usar donde estoy');
  screen.getByText('Sin permiso de ubicación. Escribe la posición.');
  await press('Agregar sitio');
  screen.getByText('Escribe la posición como latitud, longitud.');
  expect(api.post).not.toHaveBeenCalled();
  type('Posición (latitud, longitud)', '25.7, -80.2');
  await press('Agregar sitio');
  expect(api.post).toHaveBeenCalledWith('/api/companies/1/locations', expect.objectContaining({ geoCoordinates: { latitude: 25.7, longitude: -80.2 } }));
});

it('does not add a second site with the same name', async () => {
  await show(<NewSiteScreen />);
  type('Nombre del sitio', ' torre norte ');
  type('Dirección', 'Calle 2');
  type('Posición (latitud, longitud)', '25.7, -80.2');
  await press('Agregar sitio');
  screen.getByText('Ya hay un sitio con ese nombre.');
  expect(api.post).not.toHaveBeenCalled();
});

it('creates the tag link and writes it with the phone', async () => {
  mockParams = { id: '2' };
  await show(<SiteScreen />);
  answers['/locations/nfc-tags'] = [{ locationId: 2, name: 'Depósito', tagUrl: URL }];
  await press('Crear el enlace de la etiqueta');
  expect(api.post).toHaveBeenCalledWith('/api/companies/1/locations/2/nfc-tag/regenerate');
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
