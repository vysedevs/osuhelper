/** @type {import('tailwindcss').Config} */
export default {
  darkMode: ["class"],
  content: ["./index.html", "./src/**/*.{ts,tsx}"],
  theme: {
    extend: {
      colors: {
        background: "#0B0D14",
        foreground: "#F4F6FB",
        surface: {
          DEFAULT: "rgba(18, 22, 34, 0.72)",
          elevated: "rgba(26, 31, 48, 0.84)",
          subtle: "rgba(255, 255, 255, 0.04)"
        },
        border: "rgba(255, 255, 255, 0.09)",
        muted: {
          DEFAULT: "#151926",
          foreground: "#8C96B0"
        },
        osu: {
          pink: "#FF66AA",
          violet: "#7C5CFF",
          cyan: "#38BDF8",
          mint: "#34D399",
          amber: "#FBBF24",
          rose: "#FB7185"
        }
      },
      fontFamily: {
        sans: ['"Segoe UI Variable Text"', '"Inter"', 'system-ui', 'sans-serif'],
        mono: ['"Cascadia Mono"', '"JetBrains Mono"', 'Consolas', 'monospace']
      },
      boxShadow: {
        glow: "0 0 32px -6px rgba(255, 102, 170, 0.35), 0 0 18px -4px rgba(124, 92, 255, 0.25)",
        glass: "0 18px 42px -12px rgba(0, 0, 0, 0.65)"
      }
    }
  },
  plugins: []
}
