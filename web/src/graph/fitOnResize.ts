import type { Core } from 'cytoscape';

/**
 * Keeps a graph sized to its container. A graph laid out while its panel was hidden (a narrow screen's other tab) has
 * no viewport, so it is fitted again once the panel shows. Returns the cleanup.
 */
export function fitOnResize(cy: Core, element: HTMLElement, padding: number): () => void {
  if (typeof ResizeObserver === 'undefined') return () => undefined;
  const hidden = () => element.clientWidth === 0 || element.clientHeight === 0;
  let wasHidden = hidden();
  const observer = new ResizeObserver(() => {
    if (hidden()) {
      wasHidden = true;
      return;
    }
    cy.resize();
    if (wasHidden) {
      wasHidden = false;
      cy.fit(undefined, padding);
    }
  });
  observer.observe(element);
  return () => {
    observer.disconnect();
  };
}
