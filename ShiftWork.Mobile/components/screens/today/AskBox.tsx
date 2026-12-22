import { useState } from 'react';
import { useRouter } from 'expo-router';
import { Input } from '@/components/kit';
import { Button } from '@/components/ui';
import { useTranslation } from '@/i18n';

export function AskBox() {
  const { t } = useTranslation();
  const router = useRouter();
  const [text, setText] = useState('');
  const ask = () => {
    if (!text.trim()) return;
    router.navigate({ pathname: '/(tabs)/ask', params: { q: text.trim(), at: String(Date.now()) } } as any);
    setText('');
  };
  return (
    <>
      <Input label={t('ask.title')} placeholder={t('ask.example')} value={text} onChangeText={setText} onSubmitEditing={ask} returnKeyType="send" />
      <Button variant="secondary" label={t('ask.prepare')} onPress={ask} disabled={!text.trim()} />
    </>
  );
}
