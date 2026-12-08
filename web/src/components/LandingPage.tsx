import { useState, type ReactNode, type SyntheticEvent } from 'react';
import { guidedSteps } from '../api/guided';
import { t, type MessageKey } from '../i18n';
import { assistantGuideUrl } from './AssistantPanel';
import { BrandMark } from './BrandMark';
import { Icon } from './Icon';
import { LanguageSwitch } from './LanguageSwitch';
import { ThemeSwitch } from './ThemeSwitch';

const repositoryUrl = 'https://github.com/turkyilmazomer/tables-to-meaning';

/** The bundled samples, each opened straight from here. */
const samples: readonly { id: string; name: string; note: MessageKey; synthetic?: boolean }[] = [
  { id: 'chinook', name: 'Chinook', note: 'landing.sample.chinook' },
  { id: 'northwind', name: 'Northwind', note: 'landing.sample.northwind' },
  { id: 'aero', name: 'Aero', note: 'landing.sample.aero', synthetic: true },
];

/** What working with your own database involves. */
const buildFacts: readonly MessageKey[] = ['landing.build.limits', 'landing.build.export', 'landing.build.privacy'];

/** Assistants whose remote MCP support was checked in their official docs (details and sources in the guide). */
const assistants: readonly string[] = ['Claude', 'ChatGPT', 'Gemini', 'Mistral Le Chat', 'Microsoft Copilot Studio', 'VS Code · Cursor · Claude Code'];

/** Two digits, as the section and step numbers are set. */
const twoDigits = (value: number) => String(value).padStart(2, '0');

/** The file types the upload accepts. */
const sqliteTypes = '.sqlite,.sqlite3,.db,application/vnd.sqlite3,application/x-sqlite3';

/** Your own database: pick a SQLite file and open the workspace with it. */
function UploadForm({ onUpload }: { onUpload: (file: File) => void }) {
  const [file, setFile] = useState<File | null>(null);
  const submit = (event: SyntheticEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (file) onUpload(file);
  };
  return (
    <form className="landing__upload" onSubmit={submit}>
      <label className="landing__file">
        <span>{t('upload.choose')}</span>
        <input
          type="file"
          accept={sqliteTypes}
          onChange={(event) => {
            setFile(event.target.files?.[0] ?? null);
          }}
        />
      </label>
      <button type="submit" className="button" disabled={file === null}>
        {t('landing.build.cta')}
      </button>
    </form>
  );
}

/** One section of the page: a numbered label in the left column, the content on the right. */
function Section({ number, label, title, id, anchor, children }: { number: number; label: MessageKey; title: MessageKey; id: string; anchor?: string; children: ReactNode }) {
  return (
    <section id={anchor} className="landing__section" aria-labelledby={id}>
      <p className="landing__section-label">
        <span className="landing__section-number">{twoDigits(number)}</span>
        {t(label)}
      </p>
      <div className="landing__section-body">
        <h2 id={id} className="landing__section-title">
          {t(title)}
        </h2>
        {children}
      </div>
    </section>
  );
}

/**
 * The start page: what the app does, a picture of it, the two ways to start, the six steps, and trying the ontology
 * with an AI assistant over MCP as one part of the experience. Plain statements, no slogans.
 */
export function LandingPage({ onUpload }: { onUpload: (file: File) => void }) {
  const expired = new URLSearchParams(window.location.search).has('expired');
  return (
    <div className="landing">
      <header className="landing__header">
        <a className="landing__brand" href="/">
          <BrandMark />
          {t('app.title')}
        </a>
        <div className="landing__actions">
          <LanguageSwitch />
          <ThemeSwitch />
          <a className="button button--primary button--small" href="#start">
            {t('landing.openApp')}
          </a>
        </div>
      </header>
      <main className="landing__main">
        <section className="landing__hero">
          {expired && (
            <p role="alert" className="landing__notice">
              {t('session.expired')}
            </p>
          )}
          <h1 className="landing__title">{t('landing.title')}</h1>
          <p className="landing__lead">{t('landing.lead')}</p>
          <div className="landing__cta">
            <a className="button button--primary landing__cta-main" href="/app?sample=chinook">
              {t('landing.startSample')}
              <Icon name="arrow" size={15} />
            </a>
            <a className="button" href="#upload">
              {t('landing.try')}
            </a>
            <a className="landing__link" href="/example">
              {t('landing.example')}
            </a>
          </div>
          <p className="landing__note">{t('landing.note')}</p>
        </section>
        <figure className="landing__shot">
          <img className="landing-shot landing-shot--light" src="/landing/workspace-light.webp" width={1440} height={860} alt={t('landing.shotAlt')} />
          <img className="landing-shot landing-shot--dark" src="/landing/workspace-dark.webp" width={1440} height={860} alt={t('landing.shotAlt')} />
          <figcaption>
            <span className="landing__figure">{t('landing.figure')}</span>
            {t('landing.shotCaption')}
          </figcaption>
        </figure>
        <Section number={1} label="landing.section.start" title="landing.pathsTitle" id="landing-paths-title" anchor="start">
          <div className="landing__paths">
            <div className="landing__path">
              <h3>{t('landing.explore.title')}</h3>
              <p>{t('landing.explore.text')}</p>
              <ul className="landing__rows landing__samples">
                {samples.map((sample) => (
                  <li key={sample.id}>
                    <a href={`/app?sample=${sample.id}`}>
                      <strong>
                        {sample.name}
                        {sample.synthetic && <span className="badge badge--muted">{t('samples.synthetic')}</span>}
                      </strong>
                      <span>{t(sample.note)}</span>
                      <Icon name="chevron" size={14} />
                    </a>
                  </li>
                ))}
              </ul>
              <p className="landing__licenses">{t('landing.licenses')}</p>
            </div>
            <div className="landing__path" id="upload">
              <h3>{t('landing.build.title')}</h3>
              <p>{t('landing.build.text')}</p>
              <ul className="landing__rows landing__facts">
                {buildFacts.map((fact) => (
                  <li key={fact}>{t(fact)}</li>
                ))}
              </ul>
              <UploadForm onUpload={onUpload} />
            </div>
          </div>
        </Section>
        <Section number={2} label="landing.section.steps" title="landing.stepsTitle" id="landing-steps-title">
          <p className="landing__text">{t('landing.stepsLead')}</p>
          <ol className="landing__steps">
            {guidedSteps.map((step, index) => (
              <li key={step}>
                <span className="landing__number">{twoDigits(index + 1)}</span>
                <strong>{t(`guidedStep.${step}`)}</strong>
                <span>{t(`landing.learn.${step}`)}</span>
              </li>
            ))}
          </ol>
        </Section>
        <Section number={3} label="landing.section.ai" title="landing.ai.title" id="landing-assistant-title">
          <div className="landing__assistant">
            <div>
              <p className="landing__text">{t('landing.ai.text')}</p>
              <ol className="landing__flow">
                <li>{t('landing.assistant.flow1')}</li>
                <li>{t('landing.assistant.flow2')}</li>
                <li>{t('landing.assistant.flow3')}</li>
              </ol>
              <p className="landing__note">{t('landing.assistant.safety')}</p>
            </div>
            <div className="landing__assistants">
              <h3>{t('landing.assistant.listTitle')}</h3>
              <ul>
                {assistants.map((name) => (
                  <li key={name}>{name}</li>
                ))}
              </ul>
              <a href={assistantGuideUrl()} target="_blank" rel="noopener noreferrer">
                {t('landing.assistant.guide')}
              </a>
            </div>
          </div>
        </Section>
      </main>
      <footer className="landing__footer">
        <span className="landing__footer-brand">
          <BrandMark size={16} />
          {t('app.title')}
        </span>
        <nav className="landing__footer-links">
          <a href="/example">{t('landing.exampleOpen')}</a>
          <a href={`${repositoryUrl}#readme`} target="_blank" rel="noopener noreferrer">
            {t('landing.howItWorks')}
          </a>
          <a href={repositoryUrl} target="_blank" rel="noopener noreferrer">
            GitHub
          </a>
        </nav>
        <div className="landing__footer-settings">
          <LanguageSwitch />
          <ThemeSwitch />
        </div>
      </footer>
    </div>
  );
}
