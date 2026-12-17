import type { ReactNode } from 'react';
import { t } from '../i18n';
import { BrandMark } from './BrandMark';
import { LanguageSwitch } from './LanguageSwitch';
import { ThemeSwitch } from './ThemeSwitch';

/** The header of the public pages (start page, layers): the brand, the page's own links, language and theme. */
export function SiteHeader({ children }: { children?: ReactNode }) {
  return (
    <header className="landing__header">
      <a className="landing__brand" href="/">
        <BrandMark size={24} />
        {t('app.title')}
      </a>
      <div className="landing__actions">
        {children}
        <LanguageSwitch />
        <ThemeSwitch />
      </div>
    </header>
  );
}
