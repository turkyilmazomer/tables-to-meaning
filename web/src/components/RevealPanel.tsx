import type { ItemReveal, MatchResult, Suggestion } from '../api/guided';
import { t } from '../i18n';
import { describeAssumption, describeField, evidenceText, formatAnswer, sameProposal, servedModel } from '../guided/format';
import { EnglishContentNote } from './LanguageSwitch';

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

function AiSuggestion({ suggestion, match, applied }: { suggestion: Suggestion; match: MatchResult | null; applied: boolean }) {
  const evidence = suggestion.provenance.evidence.filter((item) => item.kind !== 'llm-model');
  return (
    <section className="reveal__section" aria-labelledby="reveal-ai">
      <h4 id="reveal-ai" className="reveal__heading">
        {t('reveal.ai', { model: servedModel(suggestion.provenance.evidence) })}
        {applied && <span className="badge"> {t('reveal.applied')}</span>}
      </h4>
      <p className="reveal__answer">{formatAnswer(suggestion.proposedValue)}</p>
      <p className="reveal__reason">
        {suggestion.provenance.confidence !== null && (
          <span className="badge badge--muted">{t('reveal.confidence', { value: suggestion.provenance.confidence.toFixed(2) })}</span>
        )}{' '}
        {suggestion.provenance.rationale}
      </p>
      {evidence.length > 0 && (
        <details>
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
      {match && <FieldList match={match} />}
    </section>
  );
}

/** Rule and AI suggestions, the walkthrough note and warnings, shown once the user answered or skipped. */
export function RevealPanel({ reveal }: { reveal: ItemReveal }) {
  const note = reveal.walkthrough;
  const ai = reveal.llmSuggestion;
  return (
    <div className="reveal">
      {reveal.warnings.map((warning) => (
        <p key={warning.kind} role="alert" className="reveal__warning">
          {t('warning.droppedAttributes', { columns: warning.columns.join(', ') })}
        </p>
      ))}

      <section className="reveal__section" aria-labelledby="reveal-suggestion">
        <h4 id="reveal-suggestion" className="reveal__heading">
          {ai ? t('reveal.rules') : t('reveal.suggestion')}
          {ai && reveal.appliedSource === 'rule' && <span className="badge"> {t('reveal.applied')}</span>}
        </h4>
        <p className="reveal__answer">{formatAnswer(reveal.suggestion.proposedValue)}</p>
        <p className="reveal__reason">
          <span className="badge badge--muted">{reveal.suggestion.rule}</span> {reveal.suggestion.provenance.evidence.map(evidenceText).join(' ')}
        </p>
        <FieldList match={reveal.suggestionMatch} />
      </section>

      {ai && (
        <>
          <p className="reveal__agreement">
            {sameProposal(reveal.suggestion.proposedValue, ai.proposedValue) ? t('reveal.agree') : t('reveal.disagree')}
          </p>
          <AiSuggestion suggestion={ai} match={reveal.llmMatch} applied={reveal.appliedSource === 'llm'} />
        </>
      )}

      {note && (
        <section className="reveal__section" aria-labelledby="reveal-walkthrough">
          <h4 id="reveal-walkthrough" className="reveal__heading">
            {t('reveal.walkthrough')}
          </h4>
          <EnglishContentNote />
          {note.available && note.expected && note.match ? (
            <>
              <p className="reveal__answer">{formatAnswer(note.expected)}</p>
              <FieldList match={note.match} />
              <p className="reveal__explanation">{note.explanation}</p>
              {note.assumptions.map((assumption) => (
                <p key={`${assumption.step}:${assumption.targetId}`} className="reveal__assumption">
                  {describeAssumption(assumption)}
                </p>
              ))}
            </>
          ) : (
            <p className="reveal__explanation">{t('reveal.noNote')}</p>
          )}
        </section>
      )}
    </div>
  );
}
