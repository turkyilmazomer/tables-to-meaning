import type { ReactNode } from 'react';
import type { ItemReveal, MatchResult, Suggestion } from '../api/guided';
import { getLocale, t } from '../i18n';
import { rulesDocsUrl } from './BehindTheScenes';
import { sampleLang, sampleText } from '../i18n/sampleContent';
import { describeAssumption, describeField, evidenceText, formatAnswer, sameProposal, servedModel } from '../guided/format';

function FieldList({ match }: { match: MatchResult }) {
  return (
    <ul className="field-list">
      {match.fields.map((field) => (
        <li key={field.field} className={field.matched ? 'field-list__item field-list__item--ok' : 'field-list__item field-list__item--off'}>
          {describeField(field)}
        </li>
      ))}
    </ul>
  );
}

type Source = 'rule' | 'ai' | 'guide';

interface SuggestionCardProps {
  id: string;
  source: Source;
  tag: string;
  answer: string;
  /** How the user's answer compares; absent when there is nothing to compare. */
  match: MatchResult | null;
  applied?: boolean;
  children?: ReactNode;
}

/** One source of a suggestion: who says it (tag), what it says, and whether the user's answer is the same. */
function SuggestionCard({ id, source, tag, answer, match, applied = false, children }: SuggestionCardProps) {
  return (
    <section className={`suggestion suggestion--${source}`} aria-labelledby={id}>
      <h4 id={id} className="suggestion__head">
        <span className={`source-tag source-tag--${source}`}>{tag}</span>
        {applied && <span className="source-tag source-tag--applied">{t('reveal.applied')}</span>}
        <span className="suggestion__answer">{answer}</span>
        {match && (
          <span className={`suggestion__agree suggestion__agree--${match.isMatch ? 'same' : 'differs'}`}>
            {t(match.isMatch ? 'reveal.sameAsYours' : 'reveal.differsFromYours')}
          </span>
        )}
      </h4>
      {children}
      {match && !match.isMatch && <FieldList match={match} />}
    </section>
  );
}

function AiSuggestion({ suggestion, match, applied }: { suggestion: Suggestion; match: MatchResult | null; applied: boolean }) {
  const evidence = suggestion.provenance.evidence.filter((item) => item.kind !== 'llm-model');
  const confidence = suggestion.provenance.confidence;
  return (
    <SuggestionCard
      id="reveal-ai"
      source="ai"
      tag={t('reveal.aiTag', { model: servedModel(suggestion.provenance.evidence) })}
      answer={formatAnswer(suggestion.proposedValue)}
      match={match}
      applied={applied}
    >
      {suggestion.provenance.rationale && (
        <p className="suggestion__why" lang="en">
          {suggestion.provenance.rationale}
          {getLocale() !== 'en' && <span className="suggestion__own-words" lang={getLocale()}> {t('reveal.aiOwnWords')}</span>}
        </p>
      )}
      {confidence !== null && (
        <p className="suggestion__confidence">
          <meter min={0} max={1} value={confidence} aria-hidden="true" />
          <span>{t('reveal.confidenceNote', { value: confidence.toFixed(2) })}</span>
        </p>
      )}
      {evidence.length > 0 && (
        <details className="suggestion__evidence">
          <summary>{t('reveal.evidence')}</summary>
          <ul className="reveal__evidence">
            {evidence.map((item) => (
              <li key={`${item.kind}:${item.description}`}>
                <code>{item.kind}</code> {evidenceText(item)}
              </li>
            ))}
          </ul>
        </details>
      )}
    </SuggestionCard>
  );
}

/**
 * Who suggests what, once the user answered or skipped: the rules (with the rule and its evidence), an AI model (with its
 * rationale, and its confidence marked as the model's own), and the walkthrough; each says whether the user's answer is
 * the same.
 */
export function RevealPanel({ reveal }: { reveal: ItemReveal }) {
  const note = reveal.walkthrough;
  const ai = reveal.llmSuggestion;
  const rule = reveal.suggestion.rule;
  return (
    <div className="reveal">
      {reveal.warnings.map((warning) => (
        <p key={warning.kind} role="alert" className="reveal__warning">
          {t('warning.droppedAttributes', { columns: warning.columns.join(', ') })}
        </p>
      ))}

      <SuggestionCard
        id="reveal-suggestion"
        source="rule"
        tag={rule ? t('reveal.ruleTag', { rule }) : t('reveal.suggestion')}
        answer={formatAnswer(reveal.suggestion.proposedValue)}
        match={reveal.suggestionMatch}
        applied={ai !== null && reveal.appliedSource === 'rule'}
      >
        <p className="suggestion__why">{reveal.suggestion.provenance.evidence.map(evidenceText).join(' ')}</p>
        {rule && (
          <a className="suggestion__rule-link" href={rulesDocsUrl()} target="_blank" rel="noopener noreferrer">
            {t('reveal.ruleDocs', { rule })}
          </a>
        )}
      </SuggestionCard>

      {ai && (
        <>
          <p className="reveal__agreement">{sameProposal(reveal.suggestion.proposedValue, ai.proposedValue) ? t('reveal.agree') : t('reveal.disagree')}</p>
          <AiSuggestion suggestion={ai} match={reveal.llmMatch} applied={reveal.appliedSource === 'llm'} />
        </>
      )}

      {note && (
        <SuggestionCard
          id="reveal-walkthrough"
          source="guide"
          tag={t('reveal.walkthrough')}
          answer={note.available && note.expected ? formatAnswer(note.expected) : '—'}
          match={note.available ? note.match : null}
        >
          {note.available && note.expected && note.match ? (
            <>
              {note.explanation && (
                <p className="suggestion__why" lang={sampleLang(note.explanation)}>
                  {sampleText(note.explanation)}
                </p>
              )}
              {note.assumptions.map((assumption) => (
                <p key={`${assumption.step}:${assumption.targetId}`} className="reveal__assumption">
                  {describeAssumption(assumption)}
                </p>
              ))}
            </>
          ) : (
            <p className="suggestion__why">{t('reveal.noNote')}</p>
          )}
        </SuggestionCard>
      )}
    </div>
  );
}
