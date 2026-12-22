import { themeColor } from 'src/app/core/services/theme.service';

/** A chart is a picture: it takes the colors of the theme when it is drawn, so it has to be drawn again when the theme changes. */
export const analyticsPalette = () => ({
  worked: themeColor('link'),
  scheduled: themeColor('amber'),
  open: themeColor('draft-border'),
  good: themeColor('success'),
  warning: themeColor('amber'),
  critical: themeColor('danger'),
  text: themeColor('ink-soft'),
  gridline: themeColor('line-soft'),
  axis: themeColor('line-strong'),
  surface: themeColor('paper'),
});
