import { useState, type ReactNode, type SyntheticEvent } from 'react';
import { guidedSteps, type GuidedStep } from '../api/guided';
import { t, type MessageKey } from '../i18n';
import { AnswerDuel } from './AnswerDuel';
import { AssistantConnect, CopyRow } from './AssistantConnect';
import { assistantGuideUrl } from './AssistantPanel';
import { BrandMark } from './BrandMark';
import { Icon, type IconName } from './Icon';
import { LanguageSwitch } from './LanguageSwitch';
import { SiteHeader } from './SiteHeader';
import { ThemeSwitch } from './ThemeSwitch';

const repositoryUrl = 'https://github.com/turkyilmazomer/tables-to-meaning';

/** The bundled samples, each opened straight from here. */
const samples: readonly { id: string; name: string; note: MessageKey; facts: MessageKey; synthetic?: boolean }[] = [
  { id: 'chinook', name: 'Chinook', note: 'landing.sample.chinook', facts: 'landing.sample.chinook.facts' },
  { id: 'northwind', name: 'Northwind', note: 'landing.sample.northwind', facts: 'landing.sample.northwind.facts' },
  { id: 'aero', name: 'Aero', note: 'landing.sample.aero', facts: 'landing.sample.aero.facts', synthetic: true },
];

/** A sample as a large card: a photograph of its subject beside what it is, and a link that opens it. */
function SampleCard({ sample }: { sample: (typeof samples)[number] }) {
  return (
    <li>
      <a className="landing-sample" href={`/app?sample=${sample.id}`}>
        <span className="landing-sample__image">
          <img src={`/landing/samples/${sample.id}.webp`} alt="" width={1600} height={1200} loading="lazy" />
        </span>
        <span className="landing-sample__body">
          <span className="landing-sample__name">
            {sample.name}
            {sample.synthetic && <span className="badge badge--muted">{t('samples.synthetic')}</span>}
          </span>
          <span className="landing-sample__note">{t(sample.note)}</span>
          <span className="landing-sample__facts">
            {t(sample.facts)
              .split(' · ')
              .map((fact) => (
                <span key={fact}>{fact}</span>
              ))}
          </span>
          <span className="landing-sample__open">
            {t('landing.sample.open', { name: sample.name })}
            <Icon name="arrow" size={15} />
          </span>
        </span>
      </a>
    </li>
  );
}

/** A picture for each of the six steps. */
const stepIcons: Readonly<Record<GuidedStep, IconName>> = {
  classifyTables: 'list',
  nameConcepts: 'tag',
  defineRelationships: 'graph',
  defineMetrics: 'chart',
  askQuestions: 'message',
  breakIt: 'bolt',
};

/** How a question asked in the user's assistant is answered, in four steps. */
const assistantFlow = ['ask', 'read', 'write', 'see'] as const;
const flowIcons: Readonly<Record<(typeof assistantFlow)[number], IconName>> = { ask: 'message', read: 'graph', write: 'list', see: 'eye' };

/** What the assistant can do with the app. */
const assistantCan = ['ask', 'build'] as const;
const canIcons: Readonly<Record<(typeof assistantCan)[number], IconName>> = { ask: 'search', build: 'wand' };

/** The layers shown on the start page, each opening its file on the layers page. */
const layers = ['owl', 'ossie', 'nvidia', 'wren'] as const;

/** What working with your own database involves. */
const buildFacts: readonly MessageKey[] = ['landing.build.limits', 'landing.build.export', 'landing.build.privacy'];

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

/** One band of the page, full width, with its title and content in the page column. */
function Section({ title, id, anchor, tone, children }: { title: MessageKey; id: string; anchor?: string; tone?: 'tint' | 'ink'; children: ReactNode }) {
  return (
    <section id={anchor} className={tone ? `landing__band landing__band--${tone}` : 'landing__band'} aria-labelledby={id}>
      <div className="landing__inner">
        <h2 id={id} className="landing__section-title">
          {t(title)}
        </h2>
        {children}
      </div>
    </section>
  );
}

/**
 * The start page: one question with two answers (why definitions matter), what the app does, the samples to open straight away, your own database, the
 * layers other tools read, the six steps, and trying
 * the ontology with an AI assistant over MCP. Plain statements, no slogans.
 */
export function LandingPage({ onUpload }: { onUpload: (file: File) => void }) {
  const expired = new URLSearchParams(window.location.search).has('expired');
  return (
    <div className="landing">
      <SiteHeader />
      <main className="landing__main">
        <section className="landing__hero">
          <div className="landing__inner landing__opening">
            <div>
              {expired && (
                <p role="alert" className="landing__notice">
                  {t('session.expired')}
                </p>
              )}
              <h1 className="landing__title">{t('landing.title')}</h1>
              <p className="landing__lead">{t('landing.lead')}</p>
              <p className="landing__note">{t('landing.note')}</p>
            </div>
            <AnswerDuel />
          </div>
        </section>
        <Section title="landing.samplesTitle" id="landing-samples-title" anchor="start">
          <div className="landing__intro">
            <p className="landing__text">{t('landing.explore.text')}</p>
            <a className="landing__link" href="/example">
              {t('landing.example')}
              <Icon name="arrow" size={14} />
            </a>
          </div>
          <ul className="landing__gallery">
            {samples.map((sample) => (
              <SampleCard key={sample.id} sample={sample} />
            ))}
          </ul>
          <p className="landing__licenses">
            {t('landing.licenses')} {t('landing.photoCredits')}
          </p>
        </Section>
        <Section title="landing.build.title" id="landing-own-title" anchor="upload" tone="tint">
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
        <Section title="landing.layers.title" id="landing-layers-title">
          <div className="landing__intro">
            <p className="landing__text">{t('landing.layers.text')}</p>
            <a className="landing__link" href="/layers">
              {t('landing.layers.cta')}
              <Icon name="arrow" size={14} />
            </a>
          </div>
          <ul className="landing-layers">
            {layers.map((layer) => (
              <li key={layer}>
                <a className="landing-layer" href={`/layers?sample=aero&layer=${layer}`}>
                  <strong className="landing-layer__name">{t(`layers.name.${layer}`)}</strong>
                  <span className="landing-layer__text">{t(`layers.about.${layer}`)}</span>
                </a>
              </li>
            ))}
          </ul>
        </Section>
        <Section title="landing.stepsTitle" id="landing-steps-title" tone="tint">
          <p className="landing__text">{t('landing.stepsLead')}</p>
          <ol className="landing__steps">
            {guidedSteps.map((step, index) => (
              <li key={step} className={`landing-step landing-step--${String(index + 1)}`}>
                <span className="landing-step__art" aria-hidden="true">
                  <span className="landing-step__icon">
                    <Icon name={stepIcons[step]} size={30} />
                  </span>
                  <span className="landing-step__number">{index + 1}</span>
                </span>
                <span className="landing-step__body">
                  <strong className="landing-step__title">{t(`guidedStep.${step}`)}</strong>
                  <span className="landing-step__text">{t(`landing.learn.${step}`)}</span>
                </span>
              </li>
            ))}
          </ol>
        </Section>
        <Section title="landing.ai.title" id="landing-assistant-title" tone="ink">
          <p className="landing__text">{t('landing.ai.text')}</p>
          <p className="landing__mcp">{t('landing.ai.mcp')}</p>
          <h3 className="landing__subtitle">{t('landing.ai.howTitle')}</h3>
          <ol className="landing-flow">
            {assistantFlow.map((step, index) => (
              <li key={step} className="landing-flow__step">
                <span className="landing-flow__head" aria-hidden="true">
                  <span className="landing-flow__number">{index + 1}</span>
                  <Icon name={flowIcons[step]} size={18} />
                </span>
                <strong className="landing-flow__title">{t(`landing.ai.flow.${step}`)}</strong>
                <span className="landing-flow__text">{t(`landing.ai.flow.${step}.text`)}</span>
              </li>
            ))}
          </ol>
          <h3 className="landing__subtitle">{t('landing.ai.canTitle')}</h3>
          <ul className="landing-can">
            {assistantCan.map((ability) => (
              <li key={ability} className="landing-can__item">
                <span className="landing-can__icon" aria-hidden="true">
                  <Icon name={canIcons[ability]} size={20} />
                </span>
                <strong className="landing-can__title">{t(`landing.ai.can.${ability}`)}</strong>
                <span className="landing-can__text">{t(`landing.ai.can.${ability}.text`)}</span>
              </li>
            ))}
          </ul>
          <h3 className="landing__subtitle">{t('landing.ai.startTitle')}</h3>
          <ol className="landing-start">
            <li>
              <strong className="landing-start__title">{t('landing.assistant.connectTitle')}</strong>
              <AssistantConnect idPrefix="landing-connect" />
            </li>
            <li>
              <strong className="landing-start__title">{t('landing.assistant.trySample')}</strong>
              <CopyRow value={t('landing.assistant.samplePrompt')} label={t('landing.assistant.trySample')} block />
            </li>
            <li>
              <strong className="landing-start__title">{t('landing.assistant.ownTitle')}</strong>
              <span className="landing-start__text">{t('landing.assistant.ownText')}</span>
            </li>
          </ol>
          <p className="landing__note landing__safety">{t('landing.assistant.safety')}</p>
          <a href={assistantGuideUrl()} target="_blank" rel="noopener noreferrer">
            {t('landing.assistant.guide')}
          </a>
        </Section>
      </main>
      <footer className="landing__footer">
        <span className="landing__footer-brand">
          <BrandMark size={16} />
          {t('app.title')}
        </span>
        <nav className="landing__footer-links">
          <a href="/example">{t('landing.exampleOpen')}</a>
          <a href="/layers">{t('landing.layers.cta')}</a>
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
