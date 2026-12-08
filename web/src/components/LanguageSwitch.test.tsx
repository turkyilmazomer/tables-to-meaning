import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { useSyncExternalStore } from 'react';
import { afterEach, describe, expect, it } from 'vitest';
import { getLocaleSnapshot, setLocale, subscribeLocale, t } from '../i18n';
import { sampleText } from '../i18n/sampleContent';
import { LanguageSwitch } from './LanguageSwitch';

function Page() {
  useSyncExternalStore(subscribeLocale, getLocaleSnapshot);
  return (
    <>
      <LanguageSwitch />
      <h1>{t('step.complete')}</h1>
      <p>{sampleText('What was the total revenue in 2013?')}</p>
    </>
  );
}

describe('LanguageSwitch', () => {
  afterEach(() => {
    setLocale('en');
    localStorage.clear();
  });

  it('switches every text to Turkish and back, sample content included', async () => {
    render(<Page />);
    expect(screen.getByRole('heading')).toHaveTextContent('Complete step');
    expect(screen.getByText('What was the total revenue in 2013?')).toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Türkçe' }));

    expect(screen.getByRole('heading')).toHaveTextContent('Adımı tamamla');
    expect(screen.getByRole('button', { name: 'Türkçe' })).toHaveAttribute('aria-pressed', 'true');
    expect(screen.getByRole('group', { name: 'Dil' })).toBeInTheDocument();
    expect(await screen.findByText("2013'teki toplam gelir neydi?")).toBeInTheDocument();
    expect(localStorage.getItem('ttm.lang')).toBe('tr');

    await userEvent.click(screen.getByRole('button', { name: 'English' }));
    expect(screen.getByRole('heading')).toHaveTextContent('Complete step');
  });
});
