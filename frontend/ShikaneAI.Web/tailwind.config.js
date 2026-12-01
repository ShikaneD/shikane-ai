/** SHIKANE AI palette: bell-metal ink, mist paper, patina green, bronze strike. */
export default {
  content: ['./index.html', './src/**/*.{ts,tsx}'],
  theme: {
    extend: {
      colors: {
        ink: { DEFAULT: '#16242D', soft: '#22343F', line: '#2F4552' },
        mist: { DEFAULT: '#EEF1F0', deep: '#E1E7E5' },
        patina: { DEFAULT: '#2F8F7B', dark: '#226B5C' },
        bronze: '#B8864B',
        rule: '#D3DAD8',
      },
      fontFamily: {
        display: ['Sora', 'system-ui', 'sans-serif'],
        sans: ['"IBM Plex Sans"', 'system-ui', 'sans-serif'],
        mono: ['"IBM Plex Mono"', 'ui-monospace', 'monospace'],
      },
    },
  },
}
