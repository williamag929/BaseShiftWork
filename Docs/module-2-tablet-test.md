# Módulo 2: prueba del kiosco en una tableta Android real

Haz los pasos en orden. En cada uno anota **Bien** o **Mal** en la última columna y, si salió mal, qué viste.

Fecha: ______  Tableta: ______  Android: ______  Teléfono: ______  Versión de la app: ______

## Antes de empezar

- Servidor de prueba con https y la web publicada, con esta versión. No uses datos de clientes.
- App del kiosco instalada en la tableta, generada con la dirección de ese servidor
  (`EXPO_PUBLIC_API_URL`, perfil `preview` de `eas build`).
- App Loqzen instalada en un teléfono Android con NFC, apuntando al mismo servidor.
- Una etiqueta NFC en blanco (NTAG213 o similar).
- En la web: un sitio con **Exigir PIN en el kiosco** y **Exigir foto en el kiosco**, un segundo sitio,
  y dos empleados con PIN. En **Configuración de la empresa > Kiosco**, pon la
  **Contraseña de administrador del kiosco** y agrega una pregunta de salida de tipo sí/no y obligatoria.
- En la tableta elige **ES** arriba a la derecha.

## Instalar la tableta

| # | Qué hacer | Qué se debe ver | Resultado |
|---|-----------|-----------------|-----------|
| 1 | Web: **Tabletas**, escribe un nombre y **Agregar tableta** | Un código de un solo uso | |
| 2 | Tableta: escribe el código, **Activar tableta**, elige el sitio, **Activar kiosco** | La lista de empleados, con el logo y los colores nuevos | |
| 3 | Gira la tableta (horizontal y vertical, si gira) | Nada se monta ni se corta. Los nombres largos se leen | |
| 4 | Léela a un metro | Se leen la hora, los nombres y los botones | |
| 5 | Web: **Tabletas** | La tableta aparece como activa, con su sitio | |

## Fichar con internet

| # | Qué hacer | Qué se debe ver | Resultado |
|---|-----------|-----------------|-----------|
| 6 | Toca un nombre, escribe el PIN, mira a la cámara | La foto se toma sola. Pantalla verde, **Entrada registrada** y la hora. 5 toques en total | |
| 7 | Espera 1 minuto y ficha la salida de la misma persona | Aparece la pregunta. Sin responder no deja enviar | |
| 8 | Responde y envía | Pantalla color cobre, **Salida registrada** | |
| 9 | Web: **Hojas de horas** > ese día > **Corregir** | Las dos horas, las fotos y la respuesta a la pregunta | |
| 10 | Ficha y toca **Deshacer** enseguida | **Marcación cancelada**. En la web no queda ese fichaje | |

## PIN equivocado

| # | Qué hacer | Qué se debe ver | Resultado |
|---|-----------|-----------------|-----------|
| 11 | Escribe un PIN equivocado | **PIN incorrecto**, los puntos se borran. No ficha | |
| 12 | Repite varias veces seguidas | **Demasiados intentos** y pide esperar | |

## Sin internet

| # | Qué hacer | Qué se debe ver | Resultado |
|---|-----------|-----------------|-----------|
| 13 | Con el otro empleado: modo avión, ficha entrada con su PIN correcto | **Entrada registrada** y **Sin conexión: tu PIN se revisará más tarde** | |
| 14 | Cierra la app del kiosco del todo y ábrela otra vez, todavía sin internet | La app abre. Anota qué muestra la lista | |
| 15 | Quita el modo avión y espera 2 minutos | En la web aparece el fichaje, con la hora en que se hizo, una sola vez | |
| 16 | Modo avión, ficha con un PIN equivocado, quita el modo avión | La tableta avisa que no se aceptó. En **Hojas de horas** aparece en **Fichajes de tableta no aceptados**, y no suma horas | |
| 17 | En la web, **Aceptar** ese fichaje | Ahora sí aparece en el día de la persona | |

## Menú de administrador y cambio de sitio

| # | Qué hacer | Qué se debe ver | Resultado |
|---|-----------|-----------------|-----------|
| 18 | Tableta: rueda dentada, escribe una contraseña equivocada | **Contraseña incorrecta**. No entra | |
| 19 | Escribe la contraseña correcta, **Cambiar ubicación**, elige el otro sitio y guarda | El nombre del sitio nuevo arriba | |
| 20 | Vuelve a entrar al menú y regresa al primer sitio | El primer sitio arriba | |

## Etiqueta NFC junto a la tableta

| # | Qué hacer | Qué se debe ver | Resultado |
|---|-----------|-----------------|-----------|
| 21 | Web: **Ubicaciones**, abre el sitio, **Crear enlace de etiqueta** y **Copiar** | El enlace de la etiqueta | |
| 22 | Graba el enlace en la etiqueta como URL, con la app Loqzen (Perfil, escribir etiquetas NFC) o con NFC Tools, y pégala junto a la tableta | La etiqueta queda grabada | |
| 23 | Espera 1 minuto | La tableta dice **Con la app Loqzen: acerca tu teléfono a la etiqueta junto a esta tableta** | |
| 24 | Teléfono con sesión iniciada: abre Loqzen, **Escanear etiqueta NFC** y acércalo a la etiqueta | **Entrada registrada** en ese sitio | |
| 25 | Mira la tableta antes de 1 minuto | Esa persona dice **En turno** | |
| 26 | Espera 1 minuto, con la app cerrada acerca el teléfono a la etiqueta | Se abre Loqzen y dice **Salida registrada**. Solo funciona si `t.loqzen.com` ya está configurado (ver `Docs/nfc-tags-setup.md`); si no, anótalo | |
| 27 | Ficha con la etiqueta y, antes de 1 minuto, también en la tableta, la misma acción | En la web, la hoja de horas cuenta una sola marcación | |

La tabla completa de casos del teléfono está en `Docs/nfc-tags-setup.md`, sección 4.

## Tableta pequeña (8 pulgadas, acostada) y letra grande

Si tienes una tableta de 8 pulgadas, haz estos pasos en ella. Si no, hazlos en la que tengas.

| # | Qué hacer | Qué se debe ver | Resultado |
|---|-----------|-----------------|-----------|
| 28 | Mira la parte de arriba y la de abajo de la pantalla | La barra de Android no tapa la hora ni los botones | |
| 29 | En la pantalla del PIN escribe un PIN equivocado | El teclado se ve completo y no salta cuando aparece el mensaje | |
| 30 | Android > Pantalla > tamaño de letra al máximo. Ficha con la persona del nombre más largo | **Deshacer** se ve entero. La hora y los nombres no se cortan. Deja la letra como estaba | |

## Avisos después de la salida

Antes: en la web, publica un boletín urgente y un mensaje de seguridad que exija confirmación.

| # | Qué hacer | Qué se debe ver | Resultado |
|---|-----------|-----------------|-----------|
| 31 | Ficha la salida | El boletín, con su botón siempre visible. Si el texto es largo, solo se mueve el texto | |
| 32 | Toca o desliza el texto varias veces durante más de 30 segundos | No vuelve sola al inicio mientras la tocas | |
| 33 | Toca **Omitir sin reconocer** | Vuelve al inicio. En la web, la persona sigue como pendiente en ese mensaje de seguridad | |
| 34 | Ficha entrada y salida otra vez y confirma el mensaje de seguridad | En la web, la persona aparece como confirmada | |

## Apagar la tableta

| # | Qué hacer | Qué se debe ver | Resultado |
|---|-----------|-----------------|-----------|
| 35 | Web: **Tabletas**, **Apagar** y confirma | La web la muestra apagada | |
| 36 | Espera 1 minuto y toca la tableta | **Esta tableta fue apagada** y pide un código nuevo. No deja fichar | |
| 37 | Crea otro código y escríbelo en la tableta | Vuelve la lista de empleados | |

## Notas

______________________________________________________________________
