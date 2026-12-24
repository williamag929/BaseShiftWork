# Módulo 2: prueba del kiosco en una tableta Android real

Haz los pasos en orden: cada uno cuenta con cómo quedó el anterior. En cada uno anota **Bien** o **Mal** en la
última columna y, si salió mal, qué viste.

Fecha: ______  Tableta: ______  Android: ______  Teléfono: ______  Versión de la app: ______

> ### Lo prepara el técnico
>
> - Servidor de prueba con https y la web publicada, con esta versión. No uses datos de clientes.
> - App del kiosco instalada en la tableta, generada con la dirección de ese servidor
>   (`EXPO_PUBLIC_API_URL`, perfil `preview` de `eas build`).
> - App Loqzen en un teléfono Android con NFC, apuntando al mismo servidor, **con la sesión de Empleado A**.
> - Una etiqueta NFC en blanco (NTAG213 o similar).
> - En la web, **Personas**: **Empleado A** y **Empleado B**, cada uno con su **Código PIN**. Empleado A puede
>   editar ubicaciones (para escribir la etiqueta). A Empleado B ponle un nombre largo.
>   **Ninguno de los dos tiene la entrada marcada.**
> - **Ubicaciones**: el sitio de la prueba, con **Exigir PIN en el kiosco** y **Exigir foto en el kiosco**, y un
>   segundo sitio.
> - Menú de la cuenta (arriba a la derecha) > **Configuración de la empresa**, pestaña **Kiosco**: la
>   **Contraseña de administrador del kiosco** y, en **Preguntas de encuesta de salida**, una pregunta de tipo
>   sí/no y requerida. **Guardar configuración**.

## Instalar la tableta

| # | Qué hacer | Qué se debe ver | Resultado |
|---|-----------|-----------------|-----------|
| 1 | Web: **Tabletas** (en Integraciones), escribe un nombre y **Agregar tableta** | Un código de un solo uso | |
| 2 | Tableta: escribe el código, **Activar tableta**, elige el sitio de la prueba, **Activar kiosco** | La lista de empleados, con el logo y los colores nuevos | |

Ahora, en la tableta, elige **ES** arriba a la derecha.

| # | Qué hacer | Qué se debe ver | Resultado |
|---|-----------|-----------------|-----------|
| 3 | Mira la lista (la app se queda en horizontal) | Nada se monta ni se corta. Los nombres largos se leen | |
| 4 | Léela a un metro | Se leen la hora, los nombres y los botones | |
| 5 | Web: **Tabletas** | La tableta aparece como activa | |

## Fichar con internet

| # | Qué hacer | Qué se debe ver | Resultado |
|---|-----------|-----------------|-----------|
| 6 | **Empleado A** (entrada): toca su nombre, escribe su PIN, mira a la cámara | La foto se toma sola. Pantalla verde, **Entrada registrada** y la hora en 12 horas (por ejemplo, 3:05 p. m.). 5 toques en total | |
| 7 | Espera 1 minuto y ficha la salida de **Empleado A** | Aparece la pregunta. Sin responder no deja enviar | |
| 8 | Responde y envía | Pantalla color cobre, **Salida registrada** | |
| 9 | Web: **Hojas de horas**, en el día de **Empleado A**, **Corregir** | La entrada, la salida y **Respuestas a las preguntas** | |
| 10 | **Empleado A** ficha entrada y toca **Deshacer** enseguida | **Marcación cancelada**. En la web no queda ese fichaje. Empleado A sigue fuera | |

## PIN equivocado

| # | Qué hacer | Qué se debe ver | Resultado |
|---|-----------|-----------------|-----------|
| 11 | **Empleado A**: escribe un PIN equivocado | **PIN incorrecto**, los puntos se borran. No ficha | |
| 12 | Repite varias veces seguidas | **Demasiados intentos** y pide esperar. Empleado A sigue fuera | |

## Sin internet

| # | Qué hacer | Qué se debe ver | Resultado |
|---|-----------|-----------------|-----------|
| 13 | Modo avión. **Empleado B** ficha entrada con su PIN correcto | **Entrada registrada** y **Sin conexión: tu PIN se revisará más tarde** | |
| 14 | Cierra la app del kiosco del todo y ábrela otra vez, todavía sin internet | La app abre. Anota qué muestra la lista | |
| 15 | Quita el modo avión y espera 2 minutos | En la web aparece la entrada de Empleado B, con la hora en que se hizo, una sola vez | |
| 16 | Modo avión. **Empleado B** ficha salida con un PIN equivocado. Quita el modo avión y espera 2 minutos | La tableta avisa que no se aceptó. En **Hojas de horas** aparece en **Fichajes que no se aceptaron**, y no suma horas | |
| 17 | En la web, **Aceptar** ese fichaje | La salida aparece en el día de Empleado B. Empleado B queda fuera | |

## Menú de administrador y cambio de sitio

| # | Qué hacer | Qué se debe ver | Resultado |
|---|-----------|-----------------|-----------|
| 18 | Tableta: rueda dentada, escribe una contraseña equivocada | **Contraseña incorrecta**. No entra | |
| 19 | Escribe la contraseña correcta, **Cambiar ubicación**, elige el otro sitio y **Guardar ubicación** | El nombre del sitio nuevo arriba | |
| 20 | Vuelve a entrar al menú y regresa al sitio de la prueba | El sitio de la prueba arriba | |

## Etiqueta NFC del sitio

| # | Qué hacer | Qué se debe ver | Resultado |
|---|-----------|-----------------|-----------|
| 21 | Web: **Ubicaciones**, abre el sitio en el que está ahora la tableta, **Crear enlace de etiqueta** y **Copiar** | El enlace de la etiqueta | |
| 22 | Graba la etiqueta: en la app Loqzen, **Perfil** > **Mis datos** > **Escribir etiquetas NFC para sitios** (o graba el enlace como URL con NFC Tools). Pégala junto a la tableta | La etiqueta queda grabada | |
| 23 | Espera 1 minuto | La tableta dice **Con la app Loqzen: acerca tu teléfono a la etiqueta NFC de este sitio** | |
| 24 | Teléfono (**Empleado A**): abre Loqzen, **Escanear etiqueta NFC** y acércalo a la etiqueta | **Entrada registrada** en ese sitio | |
| 25 | Mira la tableta antes de 1 minuto | Empleado A dice **En turno** | |
| 26 | Espera 1 minuto y, con la app cerrada, acerca el teléfono a la etiqueta | Se abre Loqzen y dice **Salida registrada**. Solo funciona si `t.loqzen.com` ya está configurado (ver `Docs/nfc-tags-setup.md`); si no, anótalo y ficha la salida desde la app | |
| 27 | Espera 1 minuto. Ficha la entrada de **Empleado A** con la etiqueta y enseguida, **antes de que la tableta diga En turno**, toca su nombre en la tableta y escribe su PIN | En la web, la hoja de horas cuenta una sola entrada. Empleado A queda con la entrada marcada | |

La tabla completa de casos del teléfono está en `Docs/nfc-tags-setup.md`, sección 4.

## Tableta pequeña (8 pulgadas, acostada) y letra grande

Si tienes una tableta de 8 pulgadas, haz estos pasos en ella. Si no, hazlos en la que tengas.

| # | Qué hacer | Qué se debe ver | Resultado |
|---|-----------|-----------------|-----------|
| 28 | Mira la parte de arriba y la de abajo de la pantalla | La barra de Android no tapa la hora ni los botones | |
| 29 | En la pantalla del PIN de **Empleado A** escribe un PIN equivocado | El teclado se ve completo y no salta cuando aparece el mensaje. No ficha | |
| 30 | Android > Pantalla > tamaño de letra al máximo. **Empleado B** (el del nombre largo) ficha entrada y toca **Deshacer** | **Deshacer** se ve entero. La hora y el nombre no se cortan. Empleado B sigue fuera. Deja la letra como estaba | |

## Avisos después de la salida

Antes: en la web, **Boletines** > **Nuevo boletín**, tipo **Urgente**, para todas las ubicaciones; y **Seguridad** >
**Nuevo contenido**, publicado, para todas las ubicaciones y con **Requerir reconocimiento del empleado**.

| # | Qué hacer | Qué se debe ver | Resultado |
|---|-----------|-----------------|-----------|
| 31 | **Empleado A** tiene la entrada marcada (paso 27) y la tableta tiene internet. Ficha su salida | El boletín, con su botón siempre visible. Si el texto es largo, solo se mueve el texto | |
| 32 | Toca o desliza el texto varias veces durante más de 30 segundos | No vuelve sola al inicio mientras la tocas | |
| 33 | Toca **Omitir sin reconocer** | Vuelve al inicio. En la web, **Seguridad** > **Ver cumplimiento**: Empleado A sigue en **Aún pendiente** | |
| 34 | Espera 1 minuto. **Empleado A** ficha entrada y, 1 minuto después, salida. Toca **Entendido** en el boletín y **Reconozco** en el mensaje de seguridad | En **Ver cumplimiento**, Empleado A cuenta como reconocido. Empleado A queda fuera | |

## Apagar la tableta

| # | Qué hacer | Qué se debe ver | Resultado |
|---|-----------|-----------------|-----------|
| 35 | Web: **Tabletas**, **Apagar** y, en la ventana que sale, **Apagar tableta** | La web la muestra apagada | |
| 36 | Espera 1 minuto y toca la tableta | **Esta tableta fue apagada** y pide un código nuevo. No deja fichar | |
| 37 | Crea otro código y escríbelo en la tableta | Vuelve la lista de empleados | |

## Notas

______________________________________________________________________
