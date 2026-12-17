import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { ExportPanel } from './ExportPanel';

describe('ExportPanel', () => {
  it('builds the download link from the choices and checks the base IRI', async () => {
    render(<ExportPanel sessionId="s 1" baseIri="https://ontology.omerturkyilmaz.com/chinook/" mappingAvailable={false} />);

    const link = screen.getByRole('link', { name: 'Download' });
    expect(link.getAttribute('href')).toBe(
      '/api/sessions/s%201/export?artifact=ontology&format=rdfXml&baseIri=https%3A%2F%2Fontology.omerturkyilmaz.com%2Fchinook%2F&provenance=false',
    );
    expect(screen.getByRole('option', { name: 'R2RML mapping' })).toBeDisabled();

    await userEvent.selectOptions(screen.getByLabelText('Format'), 'jsonLd');
    await userEvent.click(screen.getByLabelText(/Include provenance annotations/));
    expect(screen.getByRole('link', { name: 'Download' }).getAttribute('href')).toContain('format=jsonLd');
    expect(screen.getByRole('link', { name: 'Download' }).getAttribute('href')).toContain('provenance=true');

    await userEvent.clear(screen.getByLabelText('Base IRI'));
    await userEvent.type(screen.getByLabelText('Base IRI'), 'urn:x');
    expect(screen.getByText('Enter an absolute http or https IRI that ends with / or #.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Download' })).toBeDisabled();
  });

  it('offers the mapping and the shapes after step 3, without the provenance option', async () => {
    render(<ExportPanel sessionId="s1" baseIri="https://example.org/x/" mappingAvailable />);

    await userEvent.selectOptions(screen.getByLabelText('What'), 'shapes');

    expect(screen.getByRole('link', { name: 'Download' }).getAttribute('href')).toContain('artifact=shapes');
    expect(screen.queryByLabelText(/Include provenance annotations/)).not.toBeInTheDocument();
  });

  it('offers the models for other tools without the RDF options', async () => {
    render(<ExportPanel sessionId="s1" baseIri="https://example.org/x/" mappingAvailable />);

    await userEvent.selectOptions(screen.getByLabelText('What'), 'ossie');
    expect(screen.getByRole('link', { name: 'Download' })).toHaveAttribute('href', '/api/sessions/s1/export?artifact=ossie');
    expect(screen.getByText(/Settings → Import \/ Export/)).toBeInTheDocument();
    expect(screen.queryByLabelText('Base IRI')).not.toBeInTheDocument();

    await userEvent.selectOptions(screen.getByLabelText('What'), 'wren');
    expect(screen.getByText(/copy the tables into DuckDB first/)).toBeInTheDocument();
  });
});
