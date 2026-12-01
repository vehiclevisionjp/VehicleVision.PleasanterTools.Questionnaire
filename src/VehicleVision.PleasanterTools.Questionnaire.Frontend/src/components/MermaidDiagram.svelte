<script module lang="ts">
  import mermaidAsset from '@mermaid-js/tiny/dist/mermaid.tiny.js?url';

  interface MermaidRenderer {
    initialize(options: {
      startOnLoad: boolean;
      securityLevel: 'strict';
      htmlLabels: boolean;
      maxTextSize: number;
      maxEdges: number;
      suppressErrorRendering: boolean;
    }): void;
    render(id: string, source: string): Promise<{ svg: string }>;
  }

  let renderer: Promise<MermaidRenderer> | undefined;

  function loadRenderer(): Promise<MermaidRenderer> {
    renderer ??= new Promise((resolve, reject) => {
      const script = document.createElement('script');
      script.src = mermaidAsset;
      script.addEventListener('load', () => {
        const engine = (window as Window & { mermaid?: MermaidRenderer }).mermaid;
        if (!engine) {
          reject(new Error('Mermaid が読み込まれていません'));
          return;
        }

        engine.initialize({
          startOnLoad: false,
          securityLevel: 'strict',
          htmlLabels: false,
          maxTextSize: 4000,
          maxEdges: 50,
          suppressErrorRendering: true,
        });
        resolve(engine);
      }, { once: true });
      script.addEventListener('error', () => reject(new Error('Mermaid を読み込めませんでした')), { once: true });
      document.head.append(script);
    });
    return renderer;
  }
  let nextId = 0;

  const diagramType = /^(?:flowchart|graph)[ \t]+(?:TB|TD|BT|RL|LR)\b|^sequenceDiagram\b/u;
  // 設定、HTML、外部リソース、クリック操作を含まない静的な図だけを描画する。
  const activeSyntax = /%%|<|\b(?:https?|data|javascript):|@\{|(?:^|[;\n])[ \t]*(?:click|links?|style|linkStyle|classDef)\b/iu;

  async function renderDiagram(source: string): Promise<string> {
    if (!diagramType.test(source) || activeSyntax.test(source) || source.length > 4000) {
      return '';
    }

    const mermaid = await loadRenderer();
    const { svg } = await mermaid.render(`questionnaire-mermaid-${++nextId}`, source);
    // SVG を画像として表示する。図の要素やイベントはページの DOM へ入れない。
    return `data:image/svg+xml,${encodeURIComponent(svg)}`;
  }
</script>

<script lang="ts">
  let { source }: { source: string } = $props();
  let image = $state('');
  let failed = $state(false);

  $effect(() => {
    const current = source;
    let cancelled = false;
    image = '';
    failed = false;
    void renderDiagram(current).then(
      (result) => {
        if (!cancelled) {
          image = result;
          failed = !result;
        }
      },
      () => {
        if (!cancelled) {
          failed = true;
        }
      },
    );

    return () => { cancelled = true; };
  });
</script>

{#if image}
  <img src={image} alt="Mermaid" />
{:else if failed}
  <pre><code>{source}</code></pre>
{/if}

<style>
  img {
    display: block;
    max-inline-size: 100%;
    block-size: auto;
    margin-block: var(--space-2);
  }

  pre {
    white-space: pre-wrap;
    overflow-wrap: anywhere;
  }
</style>
