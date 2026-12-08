import type { GuidedStep } from '../api/guided';
import { guidedSteps } from '../api/guided';
import { getLocale, t } from '../i18n';

const repositoryUrl = 'https://github.com/turkyilmazomer/tables-to-meaning';

type Artifact = 'ontology' | 'mapping' | 'shapes';

/** What each step produces that can be downloaded; the mapping and shapes exist once step 3 is completed. */
const stepArtifacts: Readonly<Record<GuidedStep, readonly Artifact[]>> = {
  classifyTables: ['ontology'],
  nameConcepts: ['ontology'],
  defineRelationships: ['ontology', 'mapping', 'shapes'],
  defineMetrics: ['ontology'],
  askQuestions: [],
  breakIt: [],
};

/** The technical page in the UI language, at the section of the step when one is given. */
export function technicalDocsUrl(step: GuidedStep | null, locale = getLocale()): string {
  const page = `${repositoryUrl}/blob/main/docs/${locale === 'tr' ? 'how-it-works.tr.md' : 'how-it-works.md'}`;
  return step ? `${page}#step-${String(guidedSteps.indexOf(step) + 1)}` : page;
}

/** The table of the rules' codes (C1–C3, N1–N4, R1–R6, MT1–MT6) in the technical documentation. */
export function rulesDocsUrl(locale = getLocale()): string {
  return `${repositoryUrl}/blob/main/docs/${locale === 'tr' ? 'how-it-works.tr.md' : 'how-it-works.md'}#rules`;
}

/** The artifacts of a step that can be downloaded now. */
export function availableArtifacts(step: GuidedStep, mappingAvailable: boolean): readonly Artifact[] {
  return stepArtifacts[step].filter((artifact) => artifact === 'ontology' || mappingAvailable);
}

interface BehindTheScenesProps {
  step: GuidedStep;
  sessionId?: string | null;
  mappingAvailable?: boolean;
}

/** "Behind the scenes": what the server does in this step, its output to download and the technical page. */
export function BehindTheScenes({ step, sessionId = null, mappingAvailable = false }: BehindTheScenesProps) {
  const artifacts = sessionId ? availableArtifacts(step, mappingAvailable) : [];
  return (
    <details className="behind">
      <summary className="behind__summary">{t('behind.title')}</summary>
      <p className="behind__text">{t(`behind.${step}`)}</p>
      <ul className="behind__links">
        {artifacts.map((artifact) => (
          <li key={artifact}>
            <a href={`/api/sessions/${encodeURIComponent(sessionId ?? '')}/export?artifact=${artifact}&format=turtle`} download>
              {t(`behind.${artifact}`)}
            </a>
          </li>
        ))}
        <li>
          <a href={technicalDocsUrl(step)} target="_blank" rel="noopener noreferrer">
            {t('behind.docs')}
          </a>
        </li>
      </ul>
    </details>
  );
}
