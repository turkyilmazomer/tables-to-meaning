import { t, type MessageKey } from '../i18n';
import { assistantGuideUrl } from './AssistantPanel';
import { LanguageSwitch } from './LanguageSwitch';
import { ThemeSwitch } from './ThemeSwitch';

const repositoryUrl = 'https://github.com/turkyilmazomer/tables-to-meaning';
const steps: readonly { number: number; title: MessageKey; text: MessageKey }[] = [
  { number: 1, title: 'landing.step1.title', text: 'landing.step1.text' },
  { number: 2, title: 'landing.step2.title', text: 'landing.step2.text' },
  { number: 3, title: 'landing.step3.title', text: 'landing.step3.text' },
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

/** A small picture of an ontology: concepts as boxes, relationships as labelled arrows. */
function OntologySketch() {
  const box = (x: number, y: number, label: string, tone: 'concept' | 'list' = 'concept') => (
    <g key={label}>
      <rect x={x} y={y} width="96" height="36" rx="8" className={`landing-sketch__box landing-sketch__box--${tone}`} />
      <text x={x + 48} y={y + 22} textAnchor="middle" className="landing-sketch__label">
        {label}
      </text>
    </g>
  );
  const arrow = (x1: number, y1: number, x2: number, y2: number, label: string, lx: number, ly: number) => (
    <g key={label}>
      <line x1={x1} y1={y1} x2={x2} y2={y2} className="landing-sketch__edge" markerEnd="url(#landing-arrow)" />
      <text x={lx} y={ly} className="landing-sketch__edge-label">
        {label}
      </text>
    </g>
  );
  return (
    <svg className="landing-sketch" viewBox="0 0 320 180" role="img" aria-label={t('landing.sketch')}>
      <defs>
        <marker id="landing-arrow" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path d="M0,0 L10,5 L0,10 z" className="landing-sketch__head" />
        </marker>
      </defs>
      {arrow(122, 38, 194, 38, 'byArtist', 136, 30)}
      {arrow(74, 56, 74, 120, 'hasGenre', 80, 92)}
      {arrow(242, 56, 242, 120, 'billedTo', 248, 92)}
      {arrow(122, 138, 194, 138, 'contains', 136, 130)}
      {box(26, 20, 'Track')}
      {box(194, 20, 'Artist')}
      {box(26, 120, 'Genre', 'list')}
      {box(194, 120, 'Invoice')}
    </svg>
  );
}

/** The start page: what the app does, the three steps, asking with an AI assistant over MCP, and the example. */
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
          <div>
            <p className="landing__eyebrow">{t('landing.eyebrow')}</p>
            <h1 className="landing__title">{t('landing.title')}</h1>
            <p className="landing__lead">{t('landing.lead')}</p>
            <div className="landing__cta">
              <a className="button button--primary" href="/app">
                {t('landing.try')}
              </a>
              <a className="button" href="/example">
                {t('landing.example')}
              </a>
            </div>
            <p className="landing__note">{t('landing.note')}</p>
          </div>
          <div className="landing__visual">
            <OntologySketch />
          </div>
        </section>
        <section className="landing__steps" aria-label={t('landing.stepsLabel')}>
          {steps.map((step) => (
            <article key={step.number} className="landing__card">
              <span className="landing__number">{step.number}</span>
              <h2>{t(step.title)}</h2>
              <p>{t(step.text)}</p>
            </article>
          ))}
        </section>
        <section className="landing__assistant" aria-labelledby="landing-assistant-title">
          <div>
            <h2 id="landing-assistant-title">{t('agent.title')}</h2>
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
        <section className="landing__card landing__example">
          <div>
            <h2>{t('landing.exampleTitle')}</h2>
            <p>{t('landing.exampleText')}</p>
          </div>
          <a className="button" href="/example">
            {t('landing.exampleOpen')}
          </a>
        </section>
      </main>
      <footer className="landing__footer">
        <a href={`${repositoryUrl}#readme`} target="_blank" rel="noopener noreferrer">
          {t('landing.howItWorks')}
        </a>
        <a href={repositoryUrl} target="_blank" rel="noopener noreferrer">
          GitHub
        </a>
      </footer>
    </div>
  );
}
