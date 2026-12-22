import { ActivityIndicator, View } from 'react-native';
import PhotoCapture from '@/components/PhotoCapture';
import { Page, Row, Rows, Title } from '@/components/kit';
import { CredentialsSection } from '@/components/screens/profile/CredentialsSection';
import { NfcWriteTagEntry } from '@/components/screens/profile/NfcWriteTagEntry';
import { ProfileInfoSection } from '@/components/screens/profile/ProfileInfoSection';
import { SecuritySection } from '@/components/screens/profile/SecuritySection';
import { useProfile } from '@/hooks/useProfile';
import { useTranslation } from '@/i18n';
import { useAuthStore } from '@/store/authStore';
import { colors } from '@/styles/tokens';

export default function MyDataScreen() {
  const { t } = useTranslation();
  const { companyId, personId } = useAuthStore();
  const profile = useProfile();
  return (
    <Page back="/(tabs)/profile" refreshing={profile.refreshing} onRefresh={profile.onRefresh}>
      <Title title={t('profile.my_data')} />
      {profile.loading && !profile.person ? <ActivityIndicator color={colors.primary} /> : (
        <>
          <Rows><Row icon="camera-outline" title={t(profile.uploadingPhoto ? 'profile.uploading' : 'profile.change_photo')} onPress={() => profile.setShowPhotoCapture(true)} /></Rows>
          {/* These sections carry the side margin of the older screens. */}
          <View style={{ marginHorizontal: -16 }}>
            <ProfileInfoSection profile={profile} />
            <SecuritySection profile={profile} />
            <CredentialsSection companyId={companyId} personId={personId ?? undefined} />
            <NfcWriteTagEntry companyId={companyId} />
          </View>
        </>
      )}
      <PhotoCapture visible={profile.showPhotoCapture} onClose={() => profile.setShowPhotoCapture(false)} onCaptured={profile.handlePhotoCapture} />
    </Page>
  );
}
