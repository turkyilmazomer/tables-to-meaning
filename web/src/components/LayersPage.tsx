import { Fragment, useEffect, useMemo, useRef, useState } from 'react';
import { fetchLayers, layerKinds, type DocumentLayer, type LayerElement, type LayerElementKind, type LayerKind, type LayerSupport, type LayersView } from '../api/layers';
import { isMessageKey, t } from '../i18n';
import { blockOf, countSupport } from '../layers/blockOf';
import { Icon } from './Icon';
import { SiteHeader } from './SiteHeader';

const sampleIds = ['aero', 'chinook', 'northwind'] as const;
const sampleNames: Readonly<Record<string, string>> = { aero: 'Aero', chinook: 'Chinook', northwind: 'Northwind' };
const elementKinds: readonly LayerElementKind[] = ['metric', 'chain', 'valueClass', 'manyToMany', 'relationship', 'concept', 'valueList'];
const marks: Readonly<Record<LayerSupport, string>> = { kept: '●', partial: '◐', lost: '○' };
const guideUrl = 'https://github.com/turkyilmazomer/tables-to-meaning/blob/main/docs/layers.md';

/** The file a layer is read from: NVIDIA Auto Ontology imports the Ossie file. */
const documentOf = (layer: LayerKind): DocumentLayer => (layer === 'nvidia' ? 'ossie' : layer);

interface Selection {
  sample: string;
  layer: LayerKind;
  element: string | null;
}

/** What the address asks for, so a view can be shared as a link. */
export function selectionOf(search: string): Selection {
  const parameters = new URLSearchParams(search);
  const sample = parameters.get('sample') ?? '';
  const layer = parameters.get('layer') as LayerKind | null;
  return {
    sample: sampleNames[sample] ? sample : sampleIds[0],
    layer: layer && layerKinds.includes(layer) ? layer : 'ossie',
    element: parameters.get('element'),
  };
}

const reasonText = (reason: string): string => {
  const key = `layers.reason.${reason}`;
  return isMessageKey(key) ? t(key) : reason;
};

/** The layers as cards: what each is, and how much of the ontology it holds. Choosing one opens its file. */
function LayerCards({ elements, layer, onSelect }: { elements: readonly LayerElement[]; layer: LayerKind; onSelect: (layer: LayerKind) => void }) {
  const counts = useMemo(() => countSupport(elements), [elements]);
  return (
    <ul className="layer-cards">
      {layerKinds.map((kind) => (
        <li key={kind}>
          <button
            type="button"
            className="layer-card"
            aria-pressed={kind === layer}
            onClick={() => {
              onSelect(kind);
            }}
          >
            <strong className="layer-card__name">{t(`layers.name.${kind}`)}</strong>
            <span className="layer-card__text">{t(`layers.about.${kind}`)}</span>
            <span className="layer-card__bar" aria-hidden="true">
              {(['kept', 'partial', 'lost'] as const).map((support) => (
                <span key={support} className={`layer-card__part layer-card__part--${support}`} style={{ flexGrow: counts[kind][support] }} />
              ))}
            </span>
            <span className="layer-card__count">{t('layers.count', { kept: counts[kind].kept, partial: counts[kind].partial, lost: counts[kind].lost })}</span>
          </button>
        </li>
      ))}
    </ul>
  );
}

/** Every element against every layer. */
function Matrix({ elements, selected, layer, onSelect }: { elements: readonly LayerElement[]; selected: string | null; layer: LayerKind; onSelect: (element: string, layer: LayerKind) => void }) {
  const scroller = useRef<HTMLDivElement>(null);
  const chosen = useRef<HTMLTableRowElement>(null);
  useEffect(() => {
    // A shared link can choose a row below the fold of the table: scroll the table only, and only when it is hidden.
    const [box, row] = [scroller.current, chosen.current];
    if (box && row && (row.offsetTop < box.scrollTop || row.offsetTop + row.offsetHeight > box.scrollTop + box.clientHeight)) box.scrollTop = row.offsetTop - box.clientHeight / 2;
  }, [selected]);

  return (
    <div ref={scroller} className="layer-matrix">
      <table>
        <caption className="visually-hidden">{t('layers.matrix')}</caption>
        <thead>
          <tr>
            <th scope="col">{t('layers.element')}</th>
            {layerKinds.map((kind) => (
              <th key={kind} scope="col" className={kind === layer ? 'layer-matrix__current' : undefined}>
                {t(`layers.short.${kind}`)}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {elementKinds.map((kind) => {
            const rows = elements.filter((element) => element.kind === kind);
            return rows.length === 0 ? null : (
              <Fragment key={kind}>
                <tr className="layer-matrix__group">
                  <th scope="colgroup" colSpan={layerKinds.length + 1}>
                    {t(`layers.kind.${kind}`)}
                  </th>
                </tr>
                {rows.map((element) => (
                  <tr key={element.id} ref={element.id === selected ? chosen : undefined} className={element.id === selected ? 'layer-matrix__row layer-matrix__row--selected' : 'layer-matrix__row'}>
                    <th scope="row">
                      <button
                        type="button"
                        aria-pressed={element.id === selected}
                        onClick={() => {
                          onSelect(element.id, layer);
                        }}
                      >
                        {element.label}
                      </button>
                    </th>
                    {layerKinds.map((column) => {
                      const { support, reason } = element.layers[column];
                      return (
                        <td key={column} className={column === layer ? 'layer-matrix__current' : undefined}>
                          <button
                            type="button"
                            className={`layer-mark layer-mark--${support}`}
                            title={reasonText(reason)}
                            aria-label={`${element.label}, ${t(`layers.short.${column}`)}: ${t(`layers.support.${support}`)}`}
                            onClick={() => {
                              onSelect(element.id, column);
                            }}
                          >
                            <span aria-hidden="true">{marks[support]}</span>
                          </button>
                        </td>
                      );
                    })}
                  </tr>
                ))}
              </Fragment>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}

/** A layer's file with the chosen element marked, and what became of it there. */
function LayerFile({ view, layer, element }: { view: LayersView; layer: LayerKind; element: LayerElement | null }) {
  const file = view.documents.find((document) => document.layer === documentOf(layer));
  const lines = useMemo(() => file?.text.split('\n') ?? [], [file]);
  const cell = element?.layers[layer] ?? null;
  const block = blockOf(lines, cell?.anchor ?? null);
  const start = block?.start ?? null;
  const scroller = useRef<HTMLPreElement>(null);
  const marked = useRef<HTMLSpanElement>(null);

  useEffect(() => {
    // Scrolls the file only, never the page.
    if (scroller.current) scroller.current.scrollTop = start === null ? 0 : Math.max(0, (marked.current?.offsetTop ?? 0) - 48);
  }, [start, file]);

  if (!file) return null;
  const save = () => {
    const url = URL.createObjectURL(new Blob([file.text], { type: 'text/plain' }));
    const link = document.createElement('a');
    link.href = url;
    link.download = file.fileName;
    link.click();
    URL.revokeObjectURL(url);
  };
  return (
    <section className="layer-file" aria-labelledby="layer-file-title">
      <header className="layer-file__head">
        <h2 id="layer-file-title" className="layer-file__title">
          {t(`layers.name.${layer}`)} <code>{file.fileName}</code>
        </h2>
        <button type="button" className="button button--small" onClick={save}>
          <Icon name="download" size={14} />
          {t('export.download')}
        </button>
      </header>
      <div className="layer-file__verdict" aria-live="polite">
        {element && cell ? (
          <p>
            <span className={`layer-mark layer-mark--${cell.support}`} aria-hidden="true">
              {marks[cell.support]}
            </span>{' '}
            <strong>
              {element.label}: {t(`layers.support.${cell.support}`)}.
            </strong>{' '}
            {reasonText(cell.reason)}
          </p>
        ) : (
          <p>{t('layers.pick')}</p>
        )}
      </div>
      <pre ref={scroller} className="layer-file__text" tabIndex={0} aria-label={file.fileName}>
        <code>
          {block ? (
            <>
              {lines.slice(0, block.start).join('\n')}
              {block.start > 0 && '\n'}
              <span ref={marked} className="layer-file__block">
                {lines.slice(block.start, block.end + 1).join('\n')}
              </span>
              {'\n'}
              {lines.slice(block.end + 1).join('\n')}
            </>
          ) : (
            file.text
          )}
        </code>
      </pre>
    </section>
  );
}

/**
 * One database as its raw schema, an OWL ontology, an Apache Ossie model (the file NVIDIA Auto Ontology imports) and a
 * Wren AI manifest: what each one keeps of every element, with the file itself beside it.
 */
export function LayersPage() {
  const [selection, setSelection] = useState(() => selectionOf(window.location.search));
  const [loaded, setLoaded] = useState<LayersView | null>(null);
  const [failed, setFailed] = useState<string | null>(null);
  const { sample, layer } = selection;

  useEffect(() => {
    const controller = new AbortController();
    fetchLayers(sample, controller.signal)
      .then((view) => {
        setLoaded(view);
        setFailed(null);
      })
      .catch((reason: unknown) => {
        if (!controller.signal.aborted) setFailed(reason instanceof Error ? reason.message : String(reason));
      });
    return () => {
      controller.abort();
    };
  }, [sample]);

  const change = (next: Partial<Selection>) => {
    const updated = { ...selection, ...next };
    setSelection(updated);
    const parameters = new URLSearchParams({ sample: updated.sample, layer: updated.layer, ...(updated.element ? { element: updated.element } : {}) });
    window.history.replaceState(null, '', `${window.location.pathname}?${parameters.toString()}`);
  };

  const view = loaded?.sampleId === sample ? loaded : null;
  // Without a choice, the metric of the start page (or the sample's first metric) shows the point at once.
  const element = view?.elements.find((candidate) => candidate.id === selection.element) ?? view?.elements.find((candidate) => candidate.kind === 'metric') ?? null;

  return (
    <div className="landing layers-page">
      <SiteHeader />
      <main className="landing__main">
        <div className="layers-page__inner">
          <h1 className="layers-page__title">{t('layers.title')}</h1>
          <p className="landing__text">{t('layers.lead')}</p>
          <div className="segmented layers-page__samples" role="group" aria-label={t('layers.sample')}>
            {sampleIds.map((id) => (
              <button
                key={id}
                type="button"
                className={`segmented__option${id === sample ? ' segmented__option--active' : ''}`}
                aria-pressed={id === sample}
                onClick={() => {
                  change({ sample: id, element: null });
                }}
              >
                {sampleNames[id]}
              </button>
            ))}
          </div>
          {sample === 'aero' && <p className="layers-page__synthetic">{t('samples.syntheticBanner')}</p>}
          {failed && (
            <p role="alert" className="landing__notice">
              {failed}
            </p>
          )}
          {!view && !failed && (
            <p role="status" className="layers-page__loading">
              {t('layers.loading')}
            </p>
          )}
          {view && (
            <>
              <LayerCards
                elements={view.elements}
                layer={layer}
                onSelect={(kind) => {
                  change({ layer: kind });
                }}
              />
              <p className="layers-page__legend">
                {(['kept', 'partial', 'lost'] as const).map((support) => (
                  <span key={support}>
                    <span className={`layer-mark layer-mark--${support}`} aria-hidden="true">
                      {marks[support]}
                    </span>{' '}
                    {t(`layers.support.${support}`)}
                  </span>
                ))}
              </p>
              <div className="layers-page__columns">
                <Matrix
                  elements={view.elements}
                  selected={element?.id ?? null}
                  layer={layer}
                  onSelect={(id, kind) => {
                    change({ element: id, layer: kind });
                  }}
                />
                <LayerFile view={view} layer={layer} element={element} />
              </div>
            </>
          )}
          <section className="layers-page__fair" aria-labelledby="layers-fair-title">
            <h2 id="layers-fair-title">{t('layers.fair.title')}</h2>
            <ul>
              {(['owl', 'nvidia', 'wren', 'ossie'] as const).map((kind) => (
                <li key={kind}>
                  <strong>{t(`layers.name.${kind}`)}</strong> {t(`layers.fair.${kind}`)}
                </li>
              ))}
            </ul>
            <p>{t('layers.fair.method')}</p>
            <p>
              <a className="button button--primary" href={`/app?sample=${sample}`}>
                {t('layers.try', { name: sampleNames[sample] ?? sample })}
                <Icon name="arrow" size={14} />
              </a>{' '}
              <a href={guideUrl} target="_blank" rel="noopener noreferrer">
                {t('layers.guide')}
              </a>
            </p>
            <p className="layers-page__marks">{t('layers.trademarks')}</p>
          </section>
        </div>
      </main>
    </div>
  );
}
