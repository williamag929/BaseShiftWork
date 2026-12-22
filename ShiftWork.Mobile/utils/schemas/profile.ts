import { z } from 'zod';

export const profileSchema = z.object({
  name: z.string().min(1, 'profile.name_required'),
  email: z.string().email('profile.email_invalid'),
  phoneNumber: z.string().optional(),
});

export type ProfileFormData = z.infer<typeof profileSchema>;

export const pinChangeSchema = z.object({
  currentPin: z.string().min(4, 'profile.pin_digits').max(4, 'profile.pin_digits').regex(/^\d{4}$/, 'profile.pin_digits'),
  newPin: z.string().min(4, 'profile.pin_digits').max(4, 'profile.pin_digits').regex(/^\d{4}$/, 'profile.pin_digits'),
  confirmPin: z.string().min(1, 'profile.pin_confirm'),
}).refine((d) => d.newPin === d.confirmPin, { message: 'profile.pin_mismatch', path: ['confirmPin'] });

export type PinChangeFormData = z.infer<typeof pinChangeSchema>;
