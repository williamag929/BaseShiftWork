# Prueba de campo de Loqzen con aparatos reales

Haz las partes en este orden: teléfono Android, tableta Android, iPhone y web en Safari y Firefox.
En cada paso marca la casilla si pasó lo que dice **Debe verse**. Si no, déjala vacía y anota la falla.

Fecha: ______  Quién prueba: ______  Versión de la app: ______

## Qué anotar cuando algo falla

1. El número del paso.
2. Qué hiciste, qué esperabas y qué viste (copia el mensaje tal como salió).
3. La hora exacta.
4. El aparato, la versión del sistema y, en la web, el navegador.
5. Si tenías internet (wifi, datos o ninguno).
6. Una captura de pantalla. Tapa antes los datos de otras personas y nunca captures un PIN ni una contraseña.

## Antes de empezar (lo prepara el técnico)

- Un servidor de prueba con https, la web publicada y datos que no sean de clientes.
- La app del teléfono generada con `eas build --profile preview -p android` y la dirección de ese servidor
  (`EXPO_PUBLIC_API_URL` y `EXPO_PUBLIC_APP_URL`). Expo Go no sirve: no tiene NFC.
- Para los avisos (push) en Android, la app tiene que estar generada con las credenciales de Firebase Cloud
  Messaging cargadas en EAS. Si no lo están, anótalo y salta los pasos de avisos.
- Una empresa de prueba con: un administrador, **Empleado A** con la app, dos sitios con su punto en el mapa
  y turnos publicados para Empleado A, con al menos un día ya marcado la semana pasada.
- Una etiqueta NFC en blanco (NTAG213 o similar).
- Un correo que no esté usado en Loqzen (para crear una empresa) y otro más (para invitar a alguien).
- Una app de autenticación en el teléfono (para el segundo paso del administrador).

---

## Parte 1: teléfono Android

Necesitas: la app instalada, las cuentas de arriba y la etiqueta NFC. Entra y, en **Perfil**, elige **Español**.
El administrador no tiene la pestaña **Perfil**: la abre desde **Hoy** > **Perfil**.

### Mis horas

- [ ] 1. Con Empleado A, **Perfil** y toca las horas de la semana (o **Ver mis horas**).
  Debe verse: **Mis horas**, con las trabajadas y el día por día, y los decimales con coma (7,93 h).
- [ ] 2. Toca **Anterior** (el período de pago anterior) y vuelve.
  Debe verse: las fechas cambian y los totales coinciden con los de **Hojas de horas** en la web.
- [ ] 3. Pon modo avión y abre **Mis horas** otra vez.
  Debe verse: lo último que se supo, diciendo de cuándo es. Quita el modo avión.

### Mis datos

- [ ] 4. **Perfil** > **Mis datos**. Toca **Editar**, cambia el teléfono y **Guardar cambios**.
  Debe verse: **Cambios guardados.** y el teléfono nuevo en **Personas** en la web.
- [ ] 5. Toca **Toca para cambiar la foto** y toma una.
  Debe verse: **Foto actualizada.** y la foto nueva al volver a abrir la app.

### Ubicación permitida y foto al marcar

- [ ] 6. En un sitio de prueba (parado en él), toca **Marcar entrada** y permite la ubicación.
  Debe verse: la entrada queda marcada, sin aviso de estar fuera del sitio.
- [ ] 7. En la web, mira la entrada en **Hojas de horas**.
  Debe verse: la hora correcta y el sitio correcto.
- [ ] 8. Toca **Añadir foto (opcional)**, permite la cámara, toma la foto y toca **Marcar salida**.
  Debe verse: la salida queda marcada y la foto se ve en la web.
- [ ] 9. Lejos del sitio (más que la distancia permitida), marca la entrada. **Antes de marcar la salida**, mira en la
  web **Obras activas**: solo muestra a quien está en turno.
  Debe verse: la entrada se acepta y en **Obras activas** aparece **Lejos de la obra**. Después marca la salida.

### NFC

- [ ] 10. Con el administrador: **Perfil** > **Mis datos** > **Escribir etiquetas NFC para sitios**, elige el
  sitio y **Escribir etiqueta**. No la bloquees en la prueba.
  Debe verse: la etiqueta queda grabada.
- [ ] 11. Con Empleado A: **Escanear etiqueta NFC** y acerca el teléfono.
  Debe verse: **Entrada registrada**, con el sitio y la hora.
- [ ] 12. Espera 1 minuto, cierra la app y acerca el teléfono a la etiqueta.
  Debe verse: se abre Loqzen y dice **Salida registrada**. Necesita `t.loqzen.com` configurado
  (ver `Docs/nfc-tags-setup.md`); si no lo está, anótalo.

La tabla completa de casos de NFC está en `Docs/nfc-tags-setup.md`, sección 4.

### Avisos (push)

- [ ] 13. Con Empleado A, abre la app, permite las notificaciones y déjala en segundo plano.
- [ ] 14. En la web, **Boletines**, publica un boletín nuevo para todos los sitios.
  Debe verse: el aviso llega al teléfono en menos de 2 minutos. Al tocarlo se abre Loqzen.
- [ ] 15. En la web, **Horario**, agrega un turno para Empleado A, toca **Publicar** y confirma con **Publicar turnos**.
  Debe verse: llega el aviso y el turno aparece en **Horario** en el teléfono.

### Crear empresa, sitio e invitación desde el teléfono

- [ ] 16. Cierra sesión. En la pantalla de entrada toca **Crea una**, llena los datos con el correo sin usar y
  **Envíame el enlace**.
  Debe verse: **Revisa tu correo** y llega el enlace.
- [ ] 17. Abre el enlace, elige tu contraseña y entra. Configura el segundo paso si te lo pide.
  Debe verse: entras a la empresa nueva como administrador.
- [ ] 18. **Perfil** > **Sitios** > **Agregar sitio**, parado en el lugar, con **Usar donde estoy**.
  Debe verse: la dirección encontrada. Revisa que sea la correcta y agrega el sitio. Se abre la pantalla del
  sitio y, al volver, está en la lista.
- [ ] 19. Agrega otro sitio escribiendo solo la dirección y tocando **Buscar**.
  Debe verse: el punto encontrado, con la dirección a la que corresponde.
- [ ] 20. En los ajustes de Android, quita el permiso de ubicación a Loqzen. Agrega un tercer sitio escribiendo la
  dirección y tocando **Buscar**; si el teléfono pide el permiso, niégalo.
  Debe verse: que no se puede buscar, y el botón **Guardar sin ubicación**. Nunca pide latitud ni longitud.
  Guárdalo. (El iPhone sí encuentra direcciones sin el permiso: allí escribe una dirección inventada, que no
  exista.)
- [ ] 21. Vuelve a permitir la ubicación, abre ese sitio y toca **Usar donde estoy** > **Sí, guardar este punto**.
  Debe verse: **Ubicación guardada.** y desaparece el aviso de que el sitio no tiene ubicación.
- [ ] 22. **Perfil** > **Personas** > **Agregar persona**, con el otro correo, y **Agregar y enviar invitación**.
  Debe verse: que se agregó y recibió la invitación, y llega el correo.

### Capataz con solo sus sitios

Antes: en la web de la empresa de prueba, en **Roles y permisos**, el rol **Capataz** sin **Todos los sitios**.
Dale ese rol a una persona y, en **Sitios por persona**, solo **uno** de los dos sitios.

- [ ] 23. Entra al teléfono con esa persona.
  Debe verse: **Equipo**, **Horario** y las horas solo de la gente de su sitio. Nada del otro sitio.
- [ ] 24. Mira sus propios turnos y horas, incluidos los que haya hecho en el otro sitio.
  Debe verse: los suyos se ven siempre.
- [ ] 25. En la web, quítale el sitio. En el teléfono, en **Hoy**, desliza hacia abajo para actualizar.
  Debe verse: **Aún no tienes sitios asignados**.

---

## Parte 2: tableta Android (kiosco)

Necesitas lo que dice al principio de `Docs/module-2-tablet-test.md`.

- [ ] 26. Haz los pasos de `Docs/module-2-tablet-test.md`, del primero al último, y anota allí los resultados.
  Debe verse: lo que dice cada paso.
- [ ] 27. Mira las horas en la tableta.
  Debe verse: siempre en 12 horas (por ejemplo, 3:05 p. m.).

---

## Parte 3: iPhone

Necesitas: un iPhone XS o más nuevo (lee etiquetas sin abrir la app) y la app instalada por TestFlight o con
`eas build --profile development -p ios`. El perfil `preview` genera solo para el simulador y no sirve aquí.
La cuenta de Apple Developer y las credenciales de avisos (APNs) las prepara el técnico.

- [ ] 28. Instala, entra con Empleado A y elige **Español**.
- [ ] 29. Repite los pasos 1 a 5 (**Mis horas** y **Mis datos**).
- [ ] 30. Repite los pasos 6 a 9 (ubicación y foto). Cuando pregunte por la ubicación, elige
  **Permitir al usar la app**.
- [ ] 31. Repite los pasos 11 y 12 (NFC).
  Debe verse: la hoja de NFC del iPhone y luego **Entrada registrada** o **Salida registrada**.
- [ ] 32. Repite los pasos 13 a 15 (avisos).
- [ ] 33. Repite los pasos 18 a 22 (sitios e invitación). En el paso 20 usa una dirección inventada: el iPhone
  encuentra las direcciones reales aunque no tenga el permiso de ubicación.
- [ ] 34. Mira las pantallas **Hoy**, **Horario** y **Perfil** con la letra del sistema al máximo.
  Debe verse: nada tapado ni cortado arriba ni abajo. Deja la letra como estaba.

---

## Parte 4: web en Safari y en Firefox

Necesitas: Safari en una Mac (o iPad) y Firefox en cualquier computadora, el administrador y el idioma
español. Haz cada paso en los dos navegadores y marca las dos casillas.

| # | Qué hacer | Debe verse | Safari | Firefox |
|---|-----------|------------|--------|---------|
| 35 | Entra, con el segundo paso | El panel en español | [ ] | [ ] |
| 36 | **Horario**: agrega un turno y guárdalo | El turno en la cuadrícula, en español y con las horas en 12 horas (no sale ningún aviso) | [ ] | [ ] |
| 37 | Borra ese turno y toca **Cancelar** en la ventana | La ventana es de Loqzen (no del navegador) y el turno sigue | [ ] | [ ] |
| 38 | Bórralo otra vez y confirma. Prueba también la tecla Escape en otra ventana igual | Solo se borra al confirmar. Escape cancela | [ ] | [ ] |
| 39 | **Horario**: agrega otro turno y publícalo con el botón **Publicar** | La pregunta antes de publicar (**Publicar turnos**) y luego, abajo a la derecha, **Turnos publicados** | [ ] | [ ] |
| 40 | **Hojas de horas**: mira horas y totales | Decimales con coma, como en el teléfono. Los mismos números | [ ] | [ ] |
| 41 | **Hojas de horas**: descarga el archivo CSV y ábrelo como texto | Fechas tipo 2026-12-24 y decimales con punto | [ ] | [ ] |
| 42 | **Ubicaciones**: crea un sitio sin punto (si la latitud y la longitud salen llenas, bórralas), ábrelo de nuevo, pon el punto en el mapa y guarda | Sin punto se puede guardar y dice **Sin ubicación en el mapa**. Después el mapa carga, el punto queda guardado y el aviso desaparece | [ ] | [ ] |
| 43 | **Documentos**: sube un PDF de prueba y ábrelo | El documento se sube y se abre | [ ] | [ ] |
| 44 | Menú de la cuenta (arriba a la derecha): prueba los temas **Pátina**, **Azul**, **Chaleco** y **Musgo**, y en cada uno abre una ventana de confirmación | Se lee bien en los cuatro | [ ] | [ ] |
| 45 | Achica la ventana hasta el ancho de un teléfono | Nada se corta. Los botones de la ventana caben | [ ] | [ ] |
| 46 | Busca textos en inglés al recorrer el menú | Ninguno, salvo nombres propios y datos que tú escribiste | [ ] | [ ] |

## Notas

______________________________________________________________________
