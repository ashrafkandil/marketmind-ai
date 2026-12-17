declare module 'plotly.js-dist-min' {
  interface PlotlyChart {
    newPlot(root: HTMLElement, data: unknown[], layout?: unknown, config?: unknown): Promise<unknown>;
    react(root: HTMLElement, data: unknown[], layout?: unknown, config?: unknown): Promise<unknown>;
    purge(root: HTMLElement): void;
  }

  const Plotly: PlotlyChart;
  export default Plotly;
}
