export interface ThemePalette {
  bg: string;
  red: string;
  offWhite: string;
  deepRed: string;
}

const THEME: ThemePalette = {
  bg: "#060404",
  red: "#ff1f35",
  offWhite: "#f3ede6",
  deepRed: "#680914"
};

export function getTheme(): ThemePalette {
  return THEME;
}
