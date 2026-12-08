import { useState, type ReactNode, type SyntheticEvent } from 'react';
import { guidedSteps } from '../api/guided';
import { t, type MessageKey } from '../i18n';
import { AssistantConnect, CopyRow } from './AssistantConnect';
import { assistantGuideUrl } from './AssistantPanel';
import { BrandMark } from './BrandMark';
import { Icon } from './Icon';
import { LanguageSwitch } from './LanguageSwitch';
import { ThemeSwitch } from './ThemeSwitch';

const repositoryUrl = 'https://github.com/turkyilmazomer/tables-to-meaning';

/** The bundled samples, each opened straight from here. */
const samples: readonly { id: string; name: string; note: MessageKey; facts: MessageKey; synthetic?: boolean }[] = [
  { id: 'chinook', name: 'Chinook', note: 'landing.sample.chinook', facts: 'landing.sample.chinook.facts' },
  { id: 'northwind', name: 'Northwind', note: 'landing.sample.northwind', facts: 'landing.sample.northwind.facts' },
  { id: 'aero', name: 'Aero', note: 'landing.sample.aero', facts: 'landing.sample.aero.facts', synthetic: true },
];

/** A sample as a card: its ontology graph, what it is, and a link that opens it. */
function SampleCard({ sample }: { sample: (typeof samples)[number] }) {
  return (
    <li>
      <a className="landing-sample" href={`/app?sample=${sample.id}`}>
        <span className="landing-sample__image">
          <img className="landing-shot--light" src={`/landing/samples/${sample.id}-light.webp`} alt="" width={1920} height={1290} loading="lazy" />
          <img className="landing-shot--dark" src={`/landing/samples/${sample.id}-dark.webp`} alt="" width={1920} height={1290} loading="lazy" />
        </span>
        <span className="landing-sample__body">
          <span className="landing-sample__name">
            {sample.name}
            {sample.synthetic && <span className="badge badge--muted">{t('samples.synthetic')}</span>}
          </span>
          <span className="landing-sample__note">{t(sample.note)}</span>
          <span className="landing-sample__facts">{t(sample.facts)}</span>
          <span className="landing-sample__open">
            {t('landing.sample.open')}
            <Icon name="arrow" size={14} />
          </span>
        </span>
      </a>
    </li>
  );
}

/** What working with your own database involves. */
const buildFacts: readonly MessageKey[] = ['landing.build.limits', 'landing.build.export', 'landing.build.privacy'];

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

/** One section of the page: its number and label above a large title, then the content. */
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
            <a className="button button--primary landing__cta-main" href="#start">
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
        <Section number={1} label="landing.section.samples" title="landing.samplesTitle" id="landing-samples-title" anchor="start">
          <p className="landing__text">{t('landing.explore.text')}</p>
          <ul className="landing__gallery">
            {samples.map((sample) => (
              <SampleCard key={sample.id} sample={sample} />
            ))}
          </ul>
          <p className="landing__licenses">{t('landing.licenses')}</p>
        </Section>
        <Section number={2} label="landing.section.own" title="landing.build.title" id="landing-own-title" anchor="upload">
          <div className="landing__own">
            <div>
              <p className="landing__text">{t('landing.build.text')}</p>
              <ul className="landing__rows landing__facts">
                {buildFacts.map((fact) => (
                  <li key={fact}>{t(fact)}</li>
                ))}
              </ul>
            </div>
            <UploadForm onUpload={onUpload} />
          </div>
        </Section>
        <Section number={3} label="landing.section.steps" title="landing.stepsTitle" id="landing-steps-title">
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
          <figure className="landing__shot">
            <img className="landing-shot landing-shot--light" src="/landing/workspace-light.webp" width={1440} height={860} alt={t('landing.shotAlt')} />
            <img className="landing-shot landing-shot--dark" src="/landing/workspace-dark.webp" width={1440} height={860} alt={t('landing.shotAlt')} />
            <figcaption>
              <span className="landing__figure">{t('landing.figure')}</span>
              {t('landing.shotCaption')}
            </figcaption>
          </figure>
        </Section>
        <Section number={4} label="landing.section.ai" title="landing.ai.title" id="landing-assistant-title">
          <p className="landing__text">{t('landing.ai.text')}</p>
          <div className="landing__assistant">
            <h3 className="landing__subtitle">{t('landing.assistant.connectTitle')}</h3>
            <AssistantConnect idPrefix="landing-connect" />
            <p className="landing__label">{t('landing.assistant.trySample')}</p>
            <CopyRow value={t('landing.assistant.samplePrompt')} label={t('landing.assistant.trySample')} block />
            <h3 className="landing__subtitle">{t('landing.assistant.ownTitle')}</h3>
            <ol className="connect-steps landing__own-steps">
              <li>{t('landing.assistant.flow2')}</li>
              <li>{t('landing.assistant.flow3')}</li>
            </ol>
            <p className="landing__note">{t('landing.assistant.safety')}</p>
            <a href={assistantGuideUrl()} target="_blank" rel="noopener noreferrer">
              {t('landing.assistant.guide')}
            </a>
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
