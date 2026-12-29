/** @type {import('tailwindcss').Config} */
export default {
  content: ['./index.html', './src/**/*.{ts,tsx}'],
  theme: {
    extend: {
      colors: {
        nori: {
          bg: '#090D16',
          panel: '#0F172A',
          border: '#1E293B',
          accent: '#34D399',
        },
      },
    },
  },
  plugins: [],
}
