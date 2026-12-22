# Loqzen brand

Status: the Pátina colors were approved on December 21, 2026. The logo, the folded roof metal L, was chosen the same day. No app uses these files yet.

Design screens: https://claude.ai/artifact/8YufJJSKcmEEeBKARg5Yv5

## Colors

| Name | Value | Use |
|---|---|---|
| Deep patina | `#12322D` | Text, web side menu |
| Dark patina | `#12463F` | Main button, clock in |
| Light patina | `#CFE6DC` | Mobile top bar, current tab |
| Copper | `#A8481F` | Logo, clock out |
| Copper stripe | `#FBE9DF` and `#F0BE9F`, border `#B4572E` | Draft, waiting for a person |
| Published | `#DCEFE7`, border `#8FC0AD` | Final, people can see it |
| Carmine | `#B0123B` | Problems only |
| Link | `#0E6B62` | Links, checkboxes, focus |

Rules:
- Carmine is only for problems. Clock out is copper.
- A state always shows its name. Color is never the only signal.
- Do not use white text on light copper `#D27C48`.

## Where each file goes

| App | Replace the values in | With | Also change |
|---|---|---|---|
| Angular | `ShiftWork.Angular/src/styles/tokens.css`, after `feature/angular-design-system-screens` is merged | `angular-tokens.css` | `theme-color` in `src/index.html` and `theme_color` in `src/manifest.webmanifest` (both `#0d6efd`) |
| Mobile | `colors` in `ShiftWork.Mobile/styles/theme.ts` and `gradients` in `styles/tokens.ts` | `mobile-colors.ts` | Colors written directly in screens, and splash, icon and notification colors in `app.json` |
| Kiosk | `colors` in `ShiftWork.Kiosk/styles/tokens.ts` | `kiosk-colors.ts` | Splash and icon colors in `app.json` |
| Website | Color values in `:root` of `ShiftWork.Website/css/styles.css` | `website-colors.css` | Colors written directly in the HTML pages |
| Emails and tag page | `PeopleController.cs` (invite email) and `TagLinksController.cs` | Button `#12463F`, link `#0E6B62` | Remove the purple gradient |

The token names `navy` and `amber` stay for now, so the Angular templates do not need to change. Rename them in a separate change.

`--lz-amber` is `#D27C48`, lighter than the logo copper. The web uses that token for icons on the dark menu and for dots on white, and this value is visible on both.

Four old Angular folders still have their own blue: `features/sign-in`, `features/sign-up`, `features/forgot-password` and `features/verify-email`. Check whether they are still used before changing them.

## Web themes

`angular-themes.css` holds the three extra themes: `blue`, `vest` and `moss`. Patina is the default in `angular-tokens.css`. Load the themes file after the tokens file and set `data-theme` on the `<html>` element.

A theme changes decoration only. State colors and the logo are the same in every theme. Before using it, move the menu icons and the brand icon tile from `--lz-amber` to `--lz-accent`. The full rules are in section 11.2 of `Docs/superpowers/specs/2026-12-21-assistant-and-by-hand-mobile-design.md`.

## Logo

An L made of folded roof metal: one side patina, one side copper.

`logo/` has `mark`, `mark-one-color`, `lockup`, `lockup-on-dark` and `app-icon`, all as SVG. The letters are shapes, so no font is needed. The two options that were not chosen are in `logo/not-chosen/`.

- On dark backgrounds use `lockup-on-dark`.
- Leave free space around it, at least the width of one side of the L.

No trademark search has been done. Do one before registering or printing the logo.

## Icons

| Folder | Copy to | Also set |
|---|---|---|
| `icons/angular` | `icon-*.png` and `favicon.svg` to `ShiftWork.Angular/src/assets` (PNG files in `icons/`), `favicon.ico` to `src/` | In `index.html`, point `apple-touch-icon` to the new 180 px file. In `manifest.webmanifest`, change the name `ShiftWork Kiosk` to `Loqzen Kiosk` |
| `icons/mobile` | `ShiftWork.Mobile/assets` | In `app.json`, change `#1A6B47` to `#12463F` in splash, adaptive icon and notifications |
| `icons/kiosk` | `ShiftWork.Kiosk/assets` | In `app.json`, splash color `#0C231F`, adaptive icon color `#12463F` |

The mobile and kiosk apps need a new build to show new icons.
