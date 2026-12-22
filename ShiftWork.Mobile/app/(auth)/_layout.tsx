import { Stack } from 'expo-router';

export default function AuthLayout() {
  return (
    <Stack>
      <Stack.Screen
        name="login"
        options={{
          title: 'Login',
          headerShown: false,
        }}
      />
      <Stack.Screen
        name="pin-verify"
        options={{
          title: 'Verify PIN',
          headerShown: true,
          headerBackTitle: 'Back',
        }}
      />
      <Stack.Screen name="code" options={{ headerShown: false }} />
      <Stack.Screen name="forgot-password" options={{ headerShown: false }} />
      {/* Onboarding sandbox management after registration */}
      <Stack.Screen
        name="onboarding"
        options={{
          title: 'Get Started',
          headerShown: true,
          headerBackVisible: false,
        }}
      />
      <Stack.Screen
        name="company-select"
        options={{
          title: 'Select Company',
          headerShown: false,
        }}
      />
    </Stack>
  );
}
