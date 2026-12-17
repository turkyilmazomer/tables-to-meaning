import { useState } from 'react';
import { t } from '../i18n';

type Artifact = 'ontology' | 'mapping' | 'shapes' | SemanticLayer;
/** Models for other tools: one format each, names instead of IRIs. */
type SemanticLayer = 'ossie' | 'wren';
type Format = 'turtle' | 'rdfXml' | 'jsonLd';

const artifacts: readonly Artifact[] = ['ontology', 'mapping', 'shapes', 'ossie', 'wren'];
const guideUrl = 'https://github.com/turkyilmazomer/tables-to-meaning/blob/main/docs/layers.md';
const isSemanticLayer = (artifact: Artifact): artifact is SemanticLayer => artifact === 'ossie' || artifact === 'wren';
const formats: readonly Format[] = ['turtle', 'rdfXml', 'jsonLd'];
const baseIriPattern = /^https?:\/\/\S+[/#]$/;

interface ExportPanelProps {
  sessionId: string;
  /** The session's base IRI, offered as the default. */
  baseIri: string;
  /** Step 3 is completed, so the mapping, the shapes and the models exist. */
  mappingAvailable: boolean;
}

/** Export of the ontology (Turtle, RDF/XML, JSON-LD), the R2RML mapping, the SHACL shapes, and the models for other tools. */
export function ExportPanel({ sessionId, baseIri, mappingAvailable }: ExportPanelProps) {
  const [artifact, setArtifact] = useState<Artifact>('ontology');
  const [format, setFormat] = useState<Format>('rdfXml');
  const [iri, setIri] = useState(baseIri);
  const [provenance, setProvenance] = useState(false);
  const layer = isSemanticLayer(artifact) ? artifact : null;
  const valid = layer !== null || baseIriPattern.test(iri.trim());
  const query = new URLSearchParams(layer ? { artifact } : { artifact, format, baseIri: iri.trim(), provenance: String(provenance) });
  const href = `/api/sessions/${encodeURIComponent(sessionId)}/export?${query.toString()}`;

  return (
    <section className="kg-panel export-panel" aria-labelledby="export-title">
      <h3 id="export-title" className="step-panel__title">
        {t('export.title')}
      </h3>
      <p className="panel__hint">{t('export.intro')}</p>
      <div className="answer-form">
        <label className="answer-form__field">
          {t('export.artifact')}
          <select
            value={artifact}
            onChange={(event) => {
              setArtifact(event.target.value as Artifact);
            }}
          >
            {artifacts.map((option) => (
              <option key={option} value={option} disabled={option !== 'ontology' && !mappingAvailable}>
                {t(`export.artifact.${option}`)}
              </option>
            ))}
          </select>
        </label>
        {layer ? (
          <p className="panel__hint">
            {t(`export.hint.${layer}`)}{' '}
            <a href={guideUrl} target="_blank" rel="noopener noreferrer">
              {t('export.hint.guide')}
            </a>
            {' · '}
            <a href="/layers" target="_blank" rel="noopener noreferrer">
              {t('export.hint.compare')}
            </a>
          </p>
        ) : (
          <>
            <label className="answer-form__field">
              {t('export.format')}
              <select
                value={format}
                onChange={(event) => {
                  setFormat(event.target.value as Format);
                }}
              >
                {formats.map((option) => (
                  <option key={option} value={option}>
                    {t(`export.format.${option}`)}
                  </option>
                ))}
              </select>
            </label>
            <label className="answer-form__field">
              {t('export.baseIri')}
              <input
                value={iri}
                aria-invalid={!valid}
                onChange={(event) => {
                  setIri(event.target.value);
                }}
              />
            </label>
          </>
        )}
        {!valid && <p className="decision-card__error">{t('export.baseIriInvalid')}</p>}
        {artifact === 'ontology' && (
          <label className="answer-form__choice">
            <input
              type="checkbox"
              checked={provenance}
              onChange={(event) => {
                setProvenance(event.target.checked);
              }}
            />
            {t('export.provenance')}
          </label>
        )}
        {valid ? (
          <a className="button button--primary" href={href} download>
            {t('export.download')}
          </a>
        ) : (
          <button type="button" className="button button--primary" disabled>
            {t('export.download')}
          </button>
        )}
      </div>
    </section>
  );
}
