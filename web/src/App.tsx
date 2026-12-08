import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { checkMetric, submitDecision, type MetricFacts } from './api/guided';
import type { AnswerView, BreakRequest, DecisionChange } from './api/query';
import { BrandMark } from './components/BrandMark';
import { AiPanel } from './components/AiPanel';
import { AnswerCard, useStages } from './components/AnswerCard';
import { BreakCard } from './components/BreakCard';
import { BreakItPanel, type BreakTarget } from './components/BreakItPanel';
import { ApiStatus } from './components/ApiStatus';
import { DecisionCard, NewMetricCard } from './components/DecisionCard';
import { DetailPanel } from './components/DetailPanel';
import { ExportPanel } from './components/ExportPanel';
import { GraphPanel, type GraphView } from './components/GraphPanel';
import { KnowledgeGraphPanel } from './components/KnowledgeGraphPanel';
import { PipelinePanel } from './components/PipelinePanel';
import { QueryPanel } from './components/QueryPanel';
import { AssistantBanner, AssistantPanel } from './components/AssistantPanel';
import { ToolCard } from './components/ToolCard';
import { ToolsList, toolTitleKeys, type Tool, type ToolEntry } from './components/ToolsList';
import { ThemeSwitch } from './components/ThemeSwitch';
import { Icon } from './components/Icon';
import { useResetOnChange } from './state/useResetOnChange';
import { sessionAgentEvents } from './api/agent';
import { useAgentFeed } from './state/useAgentFeed';
import { StepBar } from './components/StepBar';
import { StepPanel } from './components/StepPanel';
import { WhyPanel } from './components/WhyPanel';
import { edgeIdsForItem } from './graph/toCytoscapeElements';
import { decisionOf, pathHighlights } from './guided/queryFormat';
import { formatNumber, t } from './i18n';
import { sampleText } from './i18n/sampleContent';
import { differenceQuestions, measuredWithoutDifference } from './guided/ontologyDifference';
import { decisionSteps, newMetricTarget, useGuided } from './state/useGuided';
import { useInstances, useWhy } from './state/useInferences';
import { useKnowledgeGraph } from './state/useKnowledgeGraph';
import { useLlm } from './state/useLlm';
import { useQueries } from './state/useQueries';
import { useDismiss } from './state/useDismiss';
import { useSamples } from './state/useSamples';
import { sessionIdFromHash, useSession } from './state/useSession';
import { setTipsHidden, tipsHidden } from './guided/guide';
import { StepGuide } from './components/StepGuide';
import { MobileTabs, type MobileView } from './components/MobileTabs';
import { AutoModeCard } from './components/AutoModeCard';
import { narrowLayoutQuery, useMediaQuery } from './state/useMediaQuery';
import { LanguageSwitch } from './components/LanguageSwitch';

/** Where the app sends a visitor who has no session: the start page, which offers the samples and the upload. */
export const startPage = '/';

interface AppProps {
  /** A database chosen on the start page: uploaded as soon as the workspace opens. */
  initialUpload?: File | null;
}

/** The workspace. It always has a session: one from the address, a sample from ?sample=, or a file from the start page. */
export function App({ initialUpload = null }: AppProps = {}) {
  const { samples, error: samplesError } = useSamples();
  const { state, start, startUpload, resume, reset, refreshOntology } = useSession();
  const guided = useGuided(state.sessionId, state.ontology !== null, refreshOntology);
  const { reload: reloadGuided } = guided;
  const llm = useLlm(
    state.sessionId,
    state.ontology !== null,
    useCallback(async () => {
      refreshOntology();
      await reloadGuided();
    }, [refreshOntology, reloadGuided]),
  );
  const [selectedClassId, setSelectedClassId] = useState<string | null>(null);
  const [graphView, setGraphView] = useState<GraphView>('concepts');
  const [whyTripleId, setWhyTripleId] = useState<string | null>(null);
  const [tool, setTool] = useState<Tool | null>(null);
  // The details panel widened for a side-by-side comparison (answers and Break it).
  const [wideDetail, setWideDetail] = useState(false);
  const [menuOpen, setMenuOpen] = useState(false);
  const menuRef = useRef<HTMLDivElement>(null);
  const menuToggleRef = useRef<HTMLButtonElement>(null);
  // The phone header menu closes on a tap outside it and on Escape (focus goes back to its button).
  const menuParts = useMemo(() => [menuToggleRef, menuRef], []);
  const closeMenu = useCallback(() => {
    setMenuOpen(false);
  }, []);
  useDismiss(menuOpen, menuParts, closeMenu);
  const [hideTips, setHideTips] = useState(() => tipsHidden());
  const narrow = useMediaQuery(narrowLayoutQuery);
  const [mobileView, setMobileView] = useState<MobileView>('steps');
  const changeTips = (hidden: boolean) => {
    setTipsHidden(hidden);
    setHideTips(hidden);
  };
  const resumed = useRef(false);
  const sessionId = state.sessionId;
  const knowledgeGraph = useKnowledgeGraph(state.ontology ? sessionId : null, guided.overview?.currentStep ?? null);
  const instancesAvailable = knowledgeGraph.state?.status === 'completed' && knowledgeGraph.quality !== null;
  const { instances } = useInstances(sessionId, selectedClassId, instancesAvailable && graphView === 'instances');
  const why = useWhy(sessionId, whyTripleId);
  const queriesAvailable = guided.overview?.steps.some((candidate) => candidate.step === 'defineMetrics' && candidate.status === 'completed') ?? false;
  const queries = useQueries(sessionId, queriesAvailable);
  // The user's own agent (MCP) asks in this session: its answers arrive live and open at once.
  // The assistant's activity, live: its queries join step 5's answers; its decisions reload the step and the ontology.
  const showAgentAnswer = useCallback(
    (answer: AnswerView) => {
      if (queriesAvailable) queries.showLive(answer);
    },
    [queriesAvailable, queries],
  );
  const showAgentDecision = useCallback(() => {
    // A failed refresh is not shown: the next decision, or the user's next action, loads the step again.
    reloadGuided().catch(() => undefined);
    refreshOntology();
  }, [reloadGuided, refreshOntology]);
  useAgentFeed(sessionId ? sessionAgentEvents(sessionId) : null, showAgentAnswer, showAgentDecision);
  const answer = queries.answer;
  const { stage, replay } = useStages(answer ? `${answer.id}:${answer.askedAt}` : '');
  const [breakTarget, setBreakTarget] = useState<BreakTarget | null>(null);
  const [breakAskedId, setBreakAskedId] = useState<string | null>(null);
  const [breakRun, setBreakRun] = useState<{ request: BreakRequest; changes: DecisionChange[] } | null>(null);
  const onCheck = useCallback((grain: string, expression: string) => (sessionId ? checkMetric(sessionId, grain, expression) : Promise.reject(new Error(t('session.expired')))), [sessionId]);
  const metricFacts = useMemo<MetricFacts>(() => {
    const tables = (state.ontology?.classes ?? []).map((ontClass) => ({
      name: ontClass.sourceTable,
      label: ontClass.label,
      columns: state.schema?.tables.find((table) => table.name === ontClass.sourceTable)?.columns.map((column) => column.name) ?? [],
    }));
    return { custom: true, template: null, choices: [], tables: tables.sort((left, right) => left.name.localeCompare(right.name)) };
  }, [state.ontology, state.schema]);

  useEffect(() => {
    if (resumed.current) return;
    const sessionId = sessionIdFromHash(window.location.hash);
    // A file from the start page, unless the address already holds the session it started (back, then forward).
    if (!sessionId && initialUpload) {
      resumed.current = true;
      startUpload(initialUpload);
      return;
    }
    if (samples === null && samplesError === null) return;
    resumed.current = true;
    if (sessionId) {
      resume(sessionId, (sampleId) => samples?.find((sample) => sample.id === sampleId));
      return;
    }
    // The start page links to /app?sample=chinook: open that sample at once, then drop the parameter.
    const requested = new URLSearchParams(window.location.search).get('sample');
    const sample = samples?.find((candidate) => candidate.id === requested);
    if (sample) {
      window.history.replaceState(null, '', window.location.pathname);
      start(sample);
      return;
    }
    if (samplesError === null) window.location.replace(startPage);
  }, [initialUpload, samples, samplesError, resume, start, startUpload]);

  // A session that expired while away: back to the start page, which says so.
  useEffect(() => {
    if (state.expired && state.sample === null) window.location.replace(`${startPage}?expired=1`);
  }, [state.expired, state.sample]);

  /** Ends the session here and goes back to the start page to pick another sample or upload a file. */
  const changeSample = () => {
    reset();
    window.location.assign(startPage);
  };

  const step = guided.step;
  const item = guided.selectedItem;
  const itemClassId =
    item?.table && state.ontology ? (state.ontology.classes.find((candidate) => candidate.sourceTable === item.targetId)?.id ?? null) : null;
  const traceHighlights = step?.step === 'askQuestions' && answer && stage >= 2 ? pathHighlights(answer.ontology.trace.paths) : null;
  const highlightedEdgeIds =
    traceHighlights?.edgeIds ?? (item && step?.step === 'defineRelationships' && state.ontology ? edgeIdsForItem(state.ontology, item.targetId) : []);
  const editableCompleted = step?.status === 'completed' && decisionSteps.includes(step.step);

  const runBreak = (request: BreakRequest, changes: DecisionChange[]) => {
    setBreakRun({ request, changes });
    void queries.runBreak(request);
  };
  const startBreak = (target: BreakTarget) => {
    setWhyTripleId(null);
    queries.clearBreak();
    setBreakTarget(target);
    if (target.kind === 'scenario') {
      const scenario = queries.questions?.scenarios.find((candidate) => candidate.id === target.scenarioId);
      runBreak({ questionId: target.questionId, scenarioId: target.scenarioId }, scenario?.changes ?? []);
    }
  };
  /** Saves the tried change as the user's decisions; a failure stays on the card with the error, nothing is lost. */
  const keepBreak = async () => {
    if (!sessionId || !breakRun) return;
    const { changes } = breakRun;
    const saved = await queries.keepBreak(async () => {
      for (const change of changes) await submitDecision(sessionId, change.step, change.targetId, change.value);
      refreshOntology();
      await guided.reload();
    });
    if (saved) setBreakTarget(null);
  };
  const selectClass = (classId: string | null) => {
    const sourceTable = state.ontology?.classes.find((candidate) => candidate.id === classId)?.sourceTable;
    const matchingItem = step?.step !== 'defineRelationships' ? step?.items.find((candidate) => candidate.targetId === sourceTable) : undefined;
    if (matchingItem) {
      guided.selectItem(matchingItem.targetId);
      setSelectedClassId(null);
      return;
    }
    guided.selectItem(null);
    setWhyTripleId(null);
    setSelectedClassId(classId);
  };

  // A "Why?" card answers the last thing the user picked: moving to another step, opening an answer or a Break it run
  // closes it, so it never hides what was picked after it.
  const whyCloseKey = `${step?.step ?? ''}|${answer ? `${answer.id}:${answer.askedAt}` : ''}|${breakTarget ? JSON.stringify(breakTarget) : ''}|${queries.broken ? 'broken' : ''}`;
  useResetOnChange(whyCloseKey, () => {
    setWhyTripleId(null);
  });
  // A tool on the right gives way to whatever the user picks next (an item, a concept, an answer, a "Why?", a step).
  const toolCloseKey = `${whyCloseKey}|${item?.targetId ?? ''}|${selectedClassId ?? ''}|${whyTripleId ?? ''}|${guided.addingMetric ? 'metric' : ''}`;
  useResetOnChange(toolCloseKey, () => {
    setTool(null);
  });

  const mappingAvailable = guided.overview?.steps.some((candidate) => candidate.step === 'defineRelationships' && candidate.status === 'completed') ?? false;
  const autoAvailable = guided.overview?.steps.some((candidate) => candidate.status === 'current' && ['classifyTables', 'nameConcepts', 'defineRelationships', 'defineMetrics'].includes(candidate.step)) ?? false;
  const knowledgeGraphSummary = (() => {
    const kg = knowledgeGraph.state;
    if (!kg || kg.status === 'notStarted') return t('more.kg.waiting');
    if (kg.status === 'failed') return t('more.kg.failed');
    if (kg.status !== 'completed') return t('more.kg.building');
    return t('more.kg.ready', { triples: formatNumber(kg.totalTriples), violations: formatNumber(knowledgeGraph.quality?.violations ?? 0) });
  })();
  const autoCard = autoAvailable && llm.status && guided.overview ? (
    <AutoModeCard busy={llm.busy || guided.busy} walkthrough={guided.overview.hasWalkthrough} onAuto={() => void llm.auto()} />
  ) : null;
  const tools: ToolEntry[] = [
    ...(sessionId ? [{ tool: 'knowledgeGraph' as const, summary: knowledgeGraphSummary }] : []),
    ...(sessionId && state.ontology ? [{ tool: 'export' as const, summary: t('more.export') }] : []),
    ...(llm.status ? [{ tool: 'ai' as const, summary: llm.status.run ? t('more.ai.ready', { model: llm.status.run.servedModels.join(', ') }) : t('more.ai.none') }] : []),
  ];
  const guidedPanel =
    guided.overview && step ? (
      <>
        {sessionId && (
          <AssistantBanner
            queriesReady={mappingAvailable}
            open={tool === 'assistant'}
            onOpen={() => {
              setTool(tool === 'assistant' ? null : 'assistant');
            }}
          />
        )}
        {step.step === 'askQuestions' && (
          <QueryPanel
            questions={queries.questions}
            selectedAnswerId={answer?.id ?? null}
            busy={queries.busy}
            error={queries.error}
            canContinue={step.status === 'current'}
            onAsk={(request) => {
              setWhyTripleId(null);
              void queries.ask(request);
            }}
            onShowAnswer={(answerId) => {
              setWhyTripleId(null);
              queries.showAnswer(answerId);
            }}
            onContinue={() => void guided.complete()}
            differenceIds={differenceQuestions(state.sample?.id)}
            noDifference={measuredWithoutDifference(state.sample?.id)}
            onOpenAssistant={
              mappingAvailable
                ? () => {
                    setTool('assistant');
                  }
                : undefined
            }
          />
        )}
        {step.step === 'breakIt' && (
          <BreakItPanel
            questions={queries.questions}
            ontology={state.ontology}
            selectedAskedId={breakAskedId}
            busy={queries.busy}
            error={breakTarget && queries.broken ? null : queries.error}
            kept={queries.kept}
            onSelectAsked={setBreakAskedId}
            onRun={startBreak}
          />
        )}
        {decisionSteps.includes(step.step) && (
          <StepPanel
            step={step}
            overview={guided.overview}
            selectedTarget={item?.targetId ?? null}
            busy={guided.busy}
            onSelect={(targetId) => {
              setSelectedClassId(null);
              setWhyTripleId(null);
              guided.selectItem(targetId);
            }}
            onComplete={() => void guided.complete()}
            onAddMetric={() => {
              setSelectedClassId(null);
              setWhyTripleId(null);
              guided.selectItem(newMetricTarget);
            }}
            footer={autoCard}
          />
        )}
        <ToolsList
          entries={tools}
          open={tool}
          onOpen={(selected) => {
            setTool(tool === selected ? null : selected);
          }}
        />
      </>
    ) : null;

  const toolBody = () => {
    if (tool === 'knowledgeGraph' && sessionId) {
      return <KnowledgeGraphPanel sessionId={sessionId} state={knowledgeGraph.state} quality={knowledgeGraph.quality} error={knowledgeGraph.error} />;
    }
    if (tool === 'export' && sessionId && state.ontology) {
      return <ExportPanel sessionId={sessionId} baseIri={state.ontology.baseIri} mappingAvailable={mappingAvailable} />;
    }
    if (tool === 'ai' && llm.status && guided.overview) {
      return (
        <AiPanel
          status={llm.status}
          preview={llm.preview}
          progress={llm.progress}
          busy={llm.busy || guided.busy}
          error={llm.error}
          autoAvailable={false}
          onPreview={(dataPolicy, model) => void llm.openPreview(dataPolicy, model)}
          onClosePreview={llm.closePreview}
          onGenerate={(dataPolicy, model) => void llm.generate(dataPolicy, model)}
          walkthrough={guided.overview.hasWalkthrough}
          onAuto={() => void llm.auto()}
        />
      );
    }
    if (tool === 'assistant' && sessionId) return <AssistantPanel sessionId={sessionId} queriesReady={mappingAvailable} />;
    return null;
  };
  const toolContent = toolBody();
  const toolCard =
    tool && toolContent ? (
      <ToolCard
        title={t(toolTitleKeys[tool])}
        onClose={() => {
          setTool(null);
        }}
      >
        {toolContent}
      </ToolCard>
    ) : null;

  const decisionCard =
    item && step ? (
      <DecisionCard
        step={step.step}
        item={item}
        editable={step.status === 'current' || editableCompleted}
        completed={editableCompleted}
        impact={guided.lastImpact}
        busy={guided.busy}
        error={guided.error}
        onSubmit={(value) => void guided.decide(value)}
        onSkip={() => void guided.skip()}
        onDismiss={() => void guided.dismiss()}
        onCheck={onCheck}
      />
    ) : null;
  const newMetricCard = guided.addingMetric ? (
    <NewMetricCard
      facts={metricFacts}
      busy={guided.busy}
      error={guided.error}
      onAdd={(metric) => void guided.addMetric(metric)}
      onCheck={onCheck}
      onCancel={() => {
        guided.selectItem(null);
      }}
    />
  ) : null;
  const whyCard = whyTripleId ? (
    <WhyPanel
      why={why.why}
      loading={why.loading}
      error={why.error}
      onExplain={setWhyTripleId}
      onClose={() => {
        setWhyTripleId(null);
      }}
    />
  ) : null;
  const answerCard =
    step?.step === 'askQuestions' && answer ? (
      <AnswerCard
        answer={answer}
        ontology={state.ontology}
        busy={queries.busy}
        stage={stage}
        onReplay={replay}
        onAskAgain={() => {
          if (answer.questionId) void queries.ask({ questionId: answer.questionId, ablation: true, regenerate: true });
        }}
        onClose={queries.closeAnswer}
        wide={wideDetail}
        onToggleWide={() => {
          setWideDetail(!wideDetail);
        }}
      />
    ) : null;
  const breakEdit = breakTarget?.kind === 'edit' ? decisionOf(state.ontology, breakTarget.elementId) : null;
  const breakQuestion = queries.broken?.question ?? queries.questions?.history.find((candidate) => candidate.id === breakAskedId)?.question;
  const breakTitle = breakQuestion === undefined ? t('guidedStep.breakIt') : sampleText(breakQuestion);
  const breakCard =
    step?.step === 'breakIt' && sessionId && breakTarget ? (
      <BreakCard
        sessionId={sessionId}
        ontology={state.ontology}
        title={breakTitle}
        edit={breakEdit}
        result={queries.broken}
        busy={queries.busy}
        error={queries.error}
        onRun={(change) => {
          if (change && breakTarget.kind === 'edit') runBreak({ askedId: breakTarget.askedId, changes: [change] }, [change]);
          else if (breakRun) runBreak(breakRun.request, breakRun.changes);
        }}
        changes={breakRun?.changes ?? []}
        onKeep={() => void keepBreak()}
        onDiscard={() => {
          queries.clearBreak();
          setBreakTarget(null);
        }}
      />
    ) : null;
  const card = toolCard ?? whyCard ?? newMetricCard ?? answerCard ?? breakCard ?? decisionCard;

  // Narrow screens show one area at a time: picking something to look at (an item, a concept, an answer, a "Why?")
  // opens the details; choosing a step opens the steps.
  // Choosing a concept in the Data view keeps the graph on screen; elsewhere a selection opens its details.
  const focusClassId = graphView === 'instances' ? null : selectedClassId;
  const focusKey = (toolCard ? `tool:${tool ?? ''}` : null) ?? item?.targetId ?? focusClassId ?? answer?.id ?? whyTripleId ?? (breakTarget ? 'break' : null) ?? (guided.addingMetric ? 'new-metric' : null);
  const [seenFocusKey, setSeenFocusKey] = useState(focusKey);
  if (focusKey !== seenFocusKey) {
    setSeenFocusKey(focusKey);
    if (focusKey !== null && narrow) setMobileView('detail');
  }
  const guide = step && guided.overview && !hideTips ? (
    <StepGuide step={step} overview={guided.overview} sessionId={sessionId} mappingAvailable={mappingAvailable} onHide={() => { changeTips(true); }} />
  ) : null;
  const graphHint = step?.step === 'classifyTables' ? t('graph.hint.tables') : t('graph.hint.concepts');
  const stepper =
    guided.overview && step ? (
      <StepBar
        overview={guided.overview}
        viewedStep={step.step}
        onSelect={(selected) => {
          guided.selectStep(selected);
          setMobileView('steps');
        }}
      />
    ) : null;

  return (
    <div className="app-shell" data-view={mobileView} data-session={state.sample ? 'active' : 'none'} data-wide={wideDetail && card !== null && (card === answerCard || card === breakCard) ? 'true' : undefined}>
      <header className="app-header">
        <div className="app-header__top">
          <div className="app-header__brand">
            <h1 className="app-title">
              <a className="app-title__home" href="/">
                <BrandMark />
                {t('app.title')}
              </a>
              {state.sample && <span className="app-title__sample"> · {state.sample.title}</span>}
            </h1>
            {!state.sample && <p className="app-tagline">{t('app.tagline')}</p>}
            {state.upload?.willTruncate && (
              <p className="synthetic-banner" role="note">
                {t('upload.truncated', { estimated: formatNumber(state.upload.estimatedTriples), limit: formatNumber(state.upload.tripleLimit) })}
              </p>
            )}
            {state.sample?.synthetic && (
              <p className="synthetic-banner" role="note" title={t('samples.syntheticBanner')}>
                <span aria-hidden="true">{t('samples.synthetic')}</span>
                <span className="visually-hidden">{t('samples.syntheticBanner')}</span>
              </p>
            )}
          </div>
          <div className="app-header__actions">
            <ApiStatus />
            <button
              ref={menuToggleRef}
              type="button"
              className="icon-button header-menu__toggle"
              aria-expanded={menuOpen}
              aria-controls="header-menu"
              aria-label={t('app.menu')}
              title={t('app.menu')}
              onClick={() => {
                setMenuOpen(!menuOpen);
              }}
            >
              <Icon name="more" size={18} />
            </button>
            {/* On phones these sit behind the menu button; on wider screens they are always shown. */}
            <div ref={menuRef} id="header-menu" className={`header-menu${menuOpen ? ' header-menu--open' : ''}`}>
              {state.sample && (
                <button
                  type="button"
                  className="button button--ghost"
                  onClick={() => {
                    setMenuOpen(false);
                    changeSample();
                  }}
                >
                  {t('app.changeSample')}
                </button>
              )}
              <LanguageSwitch />
              <ThemeSwitch />
            </div>
            {step && (
              <button
                type="button"
                className={`help-toggle${hideTips ? '' : ' help-toggle--on'}`}
                aria-pressed={!hideTips}
                aria-label={`${t('help.toggle')}: ${t(hideTips ? 'guide.show' : 'guide.hide')}`}
                title={t(hideTips ? 'guide.show' : 'guide.hide')}
                onClick={() => {
                  changeTips(!hideTips);
                }}
              >
                ?
              </button>
            )}
          </div>
        </div>
        {stepper}
      </header>
      <PipelinePanel pipeline={state.pipeline} connectionLost={state.connectionLost} guided={guidedPanel} />
      <GraphPanel
        samplesError={samplesError}
        sessionActive={state.sample !== null}
        ontology={state.ontology}
        error={state.error}
        selectedClassId={itemClassId ?? selectedClassId}
        highlightedEdgeIds={highlightedEdgeIds}
        highlightedNodeIds={traceHighlights?.nodeIds}
        onSelectClass={selectClass}
        instancesAvailable={instancesAvailable}
        view={graphView}
        onViewChange={setGraphView}
        instances={instances}
        onSelectInference={setWhyTripleId}
        whyTripleIds={whyTripleId && why.why ? [why.why.triple.id, ...why.why.premises.map((premise) => premise.triple.id)] : []}
        hint={hideTips ? null : graphHint}
      />
      <DetailPanel ontology={state.ontology} schema={state.schema} selectedClassId={selectedClassId} card={card} guide={guide} />
      {narrow && state.sample && <MobileTabs view={mobileView} onChange={setMobileView} detailBadge={card !== null} />}
    </div>
  );
}
