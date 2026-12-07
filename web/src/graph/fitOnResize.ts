import type { Core } from 'cytoscape';

/**
 * Keeps a graph sized and fitted to its container: when the panel shows again (a narrow screen's other tab) or its
 * size changes (the question bar of step 5, a resized window), the whole graph is fitted again so nothing is cut off.
 * Returns the cleanup.
 */
export function fitOnResize(cy: Core, element: HTMLElement, padding: number): () => void {
  if (typeof ResizeObserver === 'undefined') return () => undefined;
  const hidden = () => element.clientWidth === 0 || element.clientHeight === 0;
  const observer = new ResizeObserver(() => {
    if (hidden()) return;
    cy.resize();
    cy.fit(undefined, padding);
  });
  observer.observe(element);
  return () => {
    observer.disconnect();
  };
}
