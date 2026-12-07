import { guidedSteps } from '../api/guided';
import { t, type MessageKey } from '../i18n';
import { assistantGuideUrl } from './AssistantPanel';
import { Icon } from './Icon';
import { LanguageSwitch } from './LanguageSwitch';
import { ThemeSwitch } from './ThemeSwitch';

const repositoryUrl = 'https://github.com/turkyilmazomer/tables-to-meaning';

/** The bundled samples, each opened straight from here. */
const samples: readonly { id: string; name: string; note: MessageKey }[] = [
  { id: 'chinook', name: 'Chinook', note: 'landing.sample.chinook' },
  { id: 'northwind', name: 'Northwind', note: 'landing.sample.northwind' },
  { id: 'aero', name: 'Aero', note: 'landing.sample.aero' },
];

/** Assistants whose remote MCP support was checked in their official docs (details and sources in the README). */
const assistants: readonly { name: string; note: MessageKey }[] = [
  { name: 'Claude', note: 'landing.assistant.claude' },
  { name: 'ChatGPT', note: 'landing.assistant.chatgpt' },
  { name: 'Gemini', note: 'landing.assistant.gemini' },
  { name: 'Mistral Le Chat', note: 'landing.assistant.mistral' },
  { name: 'Microsoft Copilot Studio', note: 'landing.assistant.copilot' },
  { name: 'VS Code · Cursor · Claude Code', note: 'landing.assistant.editors' },
];

/**
 * The start page: what the product does (with a picture of it), the two ways to start, the six steps, asking with an
 * AI assistant over MCP as a second way to ask, and the read-only example.
 */
export function LandingPage() {
  return (
    <div className="landing">
      <header className="landing__header">
        <span className="landing__brand">{t('app.title')}</span>
        <div className="landing__actions">
          <LanguageSwitch />
          <ThemeSwitch />
          <a className="button button--primary" href="/app">
            {t('landing.openApp')}
          </a>
        </div>
      </header>
      <main className="landing__main">
        <section className="landing__hero">
          <p className="landing__eyebrow">{t('landing.eyebrow')}</p>
          <h1 className="landing__title">{t('landing.title')}</h1>
          <p className="landing__lead">{t('landing.lead')}</p>
          <div className="landing__cta">
            <a className="button button--primary landing__cta-main" href="/app?sample=chinook">
              {t('landing.startSample')}
              <Icon name="arrow" size={15} />
            </a>
            <a className="button" href="/app">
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
          <figcaption>{t('landing.shotCaption')}</figcaption>
        </figure>
        <section className="landing__paths" aria-labelledby="landing-paths-title">
          <h2 id="landing-paths-title" className="landing__section-title">
            {t('landing.pathsTitle')}
          </h2>
          <div className="landing__path">
            <h3>{t('landing.explore.title')}</h3>
            <p>{t('landing.explore.text')}</p>
            <ul className="landing__samples">
              {samples.map((sample) => (
                <li key={sample.id}>
                  <a href={`/app?sample=${sample.id}`}>
                    <strong>{sample.name}</strong>
                    <span>{t(sample.note)}</span>
                  </a>
                </li>
              ))}
            </ul>
          </div>
          <div className="landing__path">
            <h3>{t('landing.build.title')}</h3>
            <p>{t('landing.build.text')}</p>
            <ul className="landing__facts">
              <li>{t('landing.build.limits')}</li>
              <li>{t('landing.build.export')}</li>
              <li>{t('landing.build.privacy')}</li>
            </ul>
            <a className="button" href="/app">
              {t('landing.build.cta')}
            </a>
          </div>
        </section>
        <section className="landing__steps-section" aria-labelledby="landing-steps-title">
          <h2 id="landing-steps-title" className="landing__section-title">
            {t('landing.stepsTitle')}
          </h2>
          <ol className="landing__steps">
            {guidedSteps.map((step, index) => (
              <li key={step}>
                <span className="landing__number">{index + 1}</span>
                <strong>{t(`guidedStep.${step}`)}</strong>
                <span>{t(`landing.learn.${step}`)}</span>
              </li>
            ))}
          </ol>
        </section>
        <section className="landing__assistant" aria-labelledby="landing-assistant-title">
          <div>
            <h2 id="landing-assistant-title" className="landing__section-title">
              {t('agent.title')}
            </h2>
            <p>{t('landing.assistant.lead')}</p>
            <ol className="landing__flow">
              <li>{t('landing.assistant.flow1')}</li>
              <li>{t('landing.assistant.flow2')}</li>
              <li>{t('landing.assistant.flow3')}</li>
            </ol>
            <p className="landing__note">{t('landing.assistant.safety')}</p>
          </div>
          <div>
            <h3>{t('landing.assistant.listTitle')}</h3>
            <ul className="landing__assistants">
              {assistants.map((assistant) => (
                <li key={assistant.name}>
                  <strong>{assistant.name}</strong>
                  <span>{t(assistant.note)}</span>
                </li>
              ))}
            </ul>
            <a href={assistantGuideUrl()} target="_blank" rel="noopener noreferrer">
              {t('landing.assistant.guide')}
            </a>
          </div>
        </section>
      </main>
      <footer className="landing__footer">
        <a href="/example">{t('landing.exampleOpen')}</a>
        <a href={`${repositoryUrl}#readme`} target="_blank" rel="noopener noreferrer">
          {t('landing.howItWorks')}
        </a>
        <a href={repositoryUrl} target="_blank" rel="noopener noreferrer">
          GitHub
        </a>
        <div className="landing__footer-settings">
          <LanguageSwitch />
          <ThemeSwitch />
        </div>
      </footer>
    </div>
  );
}
