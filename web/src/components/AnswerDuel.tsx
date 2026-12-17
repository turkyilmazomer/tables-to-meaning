import { useState } from 'react';
import { formatNumber, t } from '../i18n';
import data from '../landing/onTime.json';
import { Icon } from './Icon';

/** "No delay at all" is late from the first minute; the certified definition is late from 15. */
const strictMinutes = 1;
const certifiedMinutes = 15;

type Side = 'schema' | 'ontology';

/**
 * The two answers Claude Sonnet 5.5 gave to one question on the Aero sample (samples/aero/precomputed/queries.json,
 * question a1), with the condition each query used. A test checks the numbers against the sample.
 */
const answers: readonly { side: Side; minutes: number; condition: string }[] = [
  { side: 'schema', minutes: strictMinutes, condition: 'DLY_MIN <= 0' },
  { side: 'ontology', minutes: certifiedMinutes, condition: 'FLT_LEG.DLY_MIN < 15' },
];

const evaluationUrl = 'https://github.com/turkyilmazomer/tables-to-meaning/blob/main/docs/query-evaluation.md';

/** The share of legs on time when a leg counts as late from this many minutes. */
export function onTimeShare(lateFromMinutes: number): number {
  return (100 * (data.onTimeBelowMinute[lateFromMinutes - 1] ?? 0)) / data.legs;
}

const percent = (value: number, digits: number) =>
  t('duel.percent', { value: formatNumber(value, { minimumFractionDigits: digits, maximumFractionDigits: digits }) });

/** What the chosen threshold means, in one sentence. */
function thresholdNote(minutes: number): string {
  if (minutes === strictMinutes) return t('duel.note.strict');
  if (minutes === certifiedMinutes) return t('duel.note.certified');
  if (minutes >= data.leaderChangesFrom) return t('duel.note.leader');
  return t('duel.note.other');
}

/** Drag the definition of "late" and watch the answer follow it. */
function Threshold() {
  const [minutes, setMinutes] = useState(strictMinutes);
  const share = onTimeShare(minutes);
  return (
    <div className="duel__threshold">
      <label className="duel__slider">
        <span>{t('duel.slider', { minutes })}</span>
        <input
          type="range"
          min={strictMinutes}
          max={data.onTimeBelowMinute.length}
          value={minutes}
          aria-valuetext={`${t('duel.slider', { minutes })}: ${percent(share, 1)}`}
          onChange={(event) => {
            setMinutes(Number(event.target.value));
          }}
        />
      </label>
      <output className="duel__live">{percent(share, 1)}</output>
      <p className="duel__note">
        {thresholdNote(minutes)}
        {minutes !== certifiedMinutes && (
          <>
            {' '}
            <button
              type="button"
              className="button button--link"
              onClick={() => {
                setMinutes(certifiedMinutes);
              }}
            >
              {t('duel.toCertified')}
            </button>
          </>
        )}
      </p>
    </div>
  );
}

/**
 * The start page's opening: one question, one model, two answers. The visitor picks one before learning where each came
 * from, then moves the definition that separates them. Everything here is bundled: no request, no model.
 */
export function AnswerDuel() {
  const [picked, setPicked] = useState<Side | null>(null);
  return (
    <section className="duel" aria-labelledby="duel-title">
      <p className="duel__eyebrow">{t('duel.eyebrow')}</p>
      <h2 id="duel-title" className="duel__question">
        {t('duel.question')}
      </h2>
      <p className="duel__prompt">{t(picked ? 'duel.revealed' : 'duel.prompt')}</p>
      <div className="duel__answers">
        {answers.map((answer) => (
          <button
            key={answer.side}
            type="button"
            className={`duel__answer${picked ? ` duel__answer--${answer.side}` : ''}`}
            aria-pressed={picked === answer.side}
            onClick={() => {
              setPicked(answer.side);
            }}
          >
            <span className="duel__value">{percent(onTimeShare(answer.minutes), 1)}</span>
            {picked && (
              <>
                <span className="duel__origin">{t(`duel.side.${answer.side}`)}</span>
                <code className="duel__condition">{answer.condition}</code>
              </>
            )}
          </button>
        ))}
      </div>
      <div aria-live="polite">
        {picked && (
          <p className="duel__verdict">
            <strong>{t(`duel.verdict.${picked}`)}</strong> {t('duel.why')}
          </p>
        )}
      </div>
      {picked && (
        <>
          <Threshold />
          <a className="button button--primary duel__cta" href="/app?sample=aero">
            {t('duel.cta')}
            <Icon name="arrow" size={14} />
          </a>
        </>
      )}
      <p className="duel__source">
        {t('duel.source')}{' '}
        <a href={evaluationUrl} target="_blank" rel="noopener noreferrer">
          {t('duel.measured')}
        </a>
      </p>
    </section>
  );
}
