import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import type { LlmPreview, LlmStatus } from '../api/llm';
import { AiPanel } from './AiPanel';

const claudeModels: LlmStatus['models'] = [{ model: 'claude-sonnet-5-5', inputPricePerMillion: 2, outputPricePerMillion: 10, isDefault: true }, { model: 'claude-opus-5-5', inputPricePerMillion: 4, outputPricePerMillion: 20, isDefault: false }];
const noProvider: LlmStatus = { configured: null, run: null, aiTables: 0, aiReferences: 0, canGenerate: true, models: claudeModels };
const precomputed: LlmStatus = {
  configured: null,
  run: {
    provider: 'Anthropic', requestedModel: 'claude-opus-5-5', servedModels: ['claude-opus-5-5', 'claude-sonnet-5-5'], promptVersion: 'm3-v1',
    dataPolicy: 'full', generatedAt: '2026-12-01T00:00:00Z', inputTokens: 1, outputTokens: 1,
  },
  aiTables: 10,
  aiReferences: 3,
  canGenerate: false,
  models: claudeModels,
};
const preview: LlmPreview = {
  provider: null, dataPolicy: 'schemaOnly', system: 'System prompt text', estimatedInputTokens: 1200, estimatedOutputTokens: 3000, estimatedCostUsd: 0.06,
  tables: [{ table: 'FLT', user: '<table name="FLT">', estimatedInputTokens: 600 }],
};

function renderPanel(status: LlmStatus, overrides: Partial<Parameters<typeof AiPanel>[0]> = {}) {
  const props = {
    status, preview: null, progress: null, busy: false, error: null, autoAvailable: true, walkthrough: false,
    onPreview: vi.fn(), onClosePreview: vi.fn(), onGenerate: vi.fn(), onAuto: vi.fn(), ...overrides,
  };
  render(<AiPanel {...props} />);
  return props;
}

describe('AiPanel', () => {
  it('says what Auto mode applies: the walkthrough in Explore, the suggestions in Build', () => {
    const { unmount } = render(
      <AiPanel status={precomputed} preview={null} progress={null} busy={false} error={null} autoAvailable walkthrough onPreview={vi.fn()} onClosePreview={vi.fn()} onGenerate={vi.fn()} onAuto={vi.fn()} />,
    );
    expect(screen.getByText(/^Apply the walkthrough's answers/)).toBeInTheDocument();
    unmount();
    renderPanel(precomputed);
    expect(screen.getByText(/^Apply suggestions/)).toBeInTheDocument();
  });

  it('shows who produced the suggestions, including fallback models, and locks generation after step 1', () => {
    renderPanel(precomputed);

    expect(screen.getByText(/answered by claude-opus-5-5, claude-sonnet-5-5/)).toBeInTheDocument();
    expect(screen.getByText(/10 tables · 3 AI-proposed references/)).toBeInTheDocument();
    expect(screen.getByText('AI suggestions can only be generated before step 1 is completed.')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Generate AI suggestions' })).not.toBeInTheDocument();
  });

  it('needs a key when the server has no provider, sends it once and clears the field', async () => {
    const props = renderPanel(noProvider);
    const generate = screen.getByRole('button', { name: 'Generate AI suggestions' });
    expect(generate).toBeDisabled();

    await userEvent.click(screen.getByLabelText('Schema only (no values)'));
    await userEvent.type(screen.getByLabelText(/Your Claude API key/), ' sk-test ');
    await userEvent.click(generate);

    expect(props.onGenerate).toHaveBeenCalledWith('schemaOnly', 'claude-sonnet-5-5', 'sk-test');
    expect(screen.getByLabelText(/Your Claude API key/)).toHaveValue('');
  });

  it('previews the exact messages with an estimate, and runs Auto mode', async () => {
    const props = renderPanel(noProvider, { preview, progress: { done: 2, total: 9 } });

    await userEvent.click(screen.getByRole('button', { name: 'Preview what is sent' }));
    await userEvent.click(screen.getByRole('button', { name: 'Auto mode' }));
    await userEvent.click(screen.getByRole('button', { name: 'Close' }));

    expect(props.onPreview).toHaveBeenCalledWith('full', 'claude-sonnet-5-5');
    expect(props.onAuto).toHaveBeenCalledOnce();
    expect(props.onClosePreview).toHaveBeenCalledOnce();
    expect(screen.getByRole('dialog')).toHaveTextContent('1 messages · about 1,200 input and 3,000 output tokens · about $0.06');
    expect(screen.getByText('<table name="FLT">')).toBeInTheDocument();
    expect(screen.getByText('Asking the model: 2 of 9 tables…')).toBeInTheDocument();
  });

  it('offers the larger model as an option, with prices, and uses the choice for preview and generation', async () => {
    const props = renderPanel(noProvider);
    const select = screen.getByLabelText(/^Model/);

    expect(select).toHaveValue('claude-sonnet-5-5');
    expect(screen.getByRole('option', { name: /claude-sonnet-5-5 · default · \$2 \/ \$10/ })).toBeInTheDocument();
    await userEvent.selectOptions(select, 'claude-opus-5-5');
    await userEvent.click(screen.getByRole('button', { name: 'Preview what is sent' }));
    await userEvent.type(screen.getByLabelText(/Your Claude API key/), 'sk-test');
    await userEvent.click(screen.getByRole('button', { name: 'Generate AI suggestions' }));

    expect(props.onPreview).toHaveBeenCalledWith('full', 'claude-opus-5-5');
    expect(props.onGenerate).toHaveBeenCalledWith('full', 'claude-opus-5-5', 'sk-test');
  });

  it('shows no model choice when the server offers a single model', () => {
    renderPanel({ ...noProvider, configured: { provider: 'Ollama', model: 'qwen3:8b' }, models: [{ model: 'qwen3:8b', inputPricePerMillion: 0, outputPricePerMillion: 0, isDefault: true }] });

    expect(screen.queryByLabelText(/^Model/)).not.toBeInTheDocument();
  });
});
