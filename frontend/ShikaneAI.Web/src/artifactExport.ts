import type { Content, TDocumentDefinitions } from 'pdfmake/interfaces'

declare global {
  interface Window {
    pdfMake: typeof import('pdfmake')
  }
}

export async function downloadArtifactPdf(title: string, markdown: string) {
  await import('pdfmake/build/pdfmake')
  await import('pdfmake/build/vfs_fonts')
  const content: Content[] = [{ text: title, style: 'title', margin: [0, 0, 0, 14] }]
  let inCodeBlock = false

  for (const sourceLine of markdown.split(/\r?\n/)) {
    if (/^\s*(```|~~~)/.test(sourceLine)) {
      inCodeBlock = !inCodeBlock
      continue
    }

    const heading = sourceLine.match(/^ {0,3}(#{1,6})\s+(.+)$/)
    if (heading) {
      const depth = Math.min(heading[1].length, 3)
      content.push({ text: stripInlineMarkdown(heading[2]), style: `h${depth}`, margin: [0, 8, 0, 3] })
    } else if (inCodeBlock) {
      content.push({ text: sourceLine || ' ', style: 'code' })
    } else {
      const cleanLine = stripInlineMarkdown(sourceLine)
      content.push({ text: cleanLine || ' ', style: 'body' })
    }
  }

  const definition: TDocumentDefinitions = {
    content,
    defaultStyle: { font: 'Roboto', fontSize: 10, lineHeight: 1.25 },
    styles: {
      title: { fontSize: 20, bold: true, color: '#16242D' },
      h1: { fontSize: 17, bold: true, color: '#16242D' },
      h2: { fontSize: 14, bold: true, color: '#16242D' },
      h3: { fontSize: 12, bold: true, color: '#16242D' },
      body: { color: '#22343F' },
      code: { font: 'Roboto', fontSize: 8, color: '#22343F', margin: [12, 1, 0, 1] },
    },
    pageMargins: [48, 48, 48, 48],
    footer: (currentPage, pageCount) => ({
      text: `${currentPage} / ${pageCount}`,
      alignment: 'right',
      margin: [0, 0, 48, 20],
      fontSize: 8,
      color: '#65747C',
    }),
  }

  await window.pdfMake.createPdf(definition).download(`${filenameStem(title)}.pdf`)
}

function stripInlineMarkdown(line: string) {
  return line
    .replace(/!\[([^\]]*)\]\([^)]+\)/g, '$1')
    .replace(/\[([^\]]+)\]\([^)]+\)/g, '$1')
    .replace(/^ {0,3}>\s?/, '')
    .replace(/^\s*[-*+]\s+/, '• ')
    .replace(/^\s*\d+\.\s+/, '• ')
    .replace(/(`+)(.*?)\1/g, '$2')
    .replace(/(\*\*|__)(.*?)\1/g, '$2')
    .replace(/(\*|_)(.*?)\1/g, '$2')
    .replace(/~~(.*?)~~/g, '$1')
    .replace(/^[-*_]{3,}\s*$/, '')
}

function filenameStem(title: string) {
  const stem = title.toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, '').slice(0, 80)
  return stem || 'artifact'
}
