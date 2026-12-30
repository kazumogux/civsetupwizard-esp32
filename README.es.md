# CivSetupWizard - ESP32

[English](README.md) | [日本語](README.ja.md) | Español | [中文](README.zh.md) | [Português](README.pt.md) | [한국어](README.ko.md)

**Versión v1.1.1**

CivSetupWizard - ESP32 es un asistente de configuración para Windows para
instalar kaiHEN en una Switch 2 (FW 23.0.1) usando Civ VII. Se necesitan una
placa ESP32-S3 y una tarjeta microSD. No es una herramienta solo para PC.

> El ESP32 se une al lobby inalámbrico de Civ VII e instala la partida del autoloader.

Te guía por: grabar Civ-Autoloader
en un ESP32-S3 N16R8 por COM, ajustes de la consola, preparación de la tarjeta
SD, instalación de la partida del autoloader (el ESP32 se une al lobby
inalámbrico de Civ VII; no hay que teclear, así que la distribución JIS/US y
los modelos exclusivos de Japón no importan), instalación de software casero
(.nro) y activación opcional de exFAT.

- Sistema operativo: Windows 10 / 11 (64 bits)
- Idioma de la interfaz: **日本語 / English / Español / 中文 / Português / 한국어** (se detecta del
  idioma de Windows y se puede cambiar en la aplicación)

## Capturas de pantalla

<img src="docs/screenshots/es-1.png" alt="1 Léeme" width="49%"> <img src="docs/screenshots/es-3.png" alt="3 Grabar" width="49%">

<img src="docs/screenshots/es-5.png" alt="5 Tarjeta SD" width="49%"> <img src="docs/screenshots/es-10.png" alt="10 Express" width="49%">

## ⚠️ Lee esto primero

- **Solo para Nintendo Switch 2 con la versión del sistema 23.0.1.** No
  funcionará en otras versiones.
- Modificar la consola puede infringir las condiciones de Nintendo. **Tu
  consola o tu cuenta pueden ser baneadas.**
- **Mantén la Switch sin conexión** durante y después del proceso (sin eShop,
  juego en línea ni actualizaciones del sistema).
- **Todo es bajo tu responsabilidad.** El autor no responde de daños ni de
  pérdida de datos.
- Esta herramienta **no crea su propio exploit ni payload**. Graba el paquete
  oficial de [SeanHeuc/Civ-Autoloader](https://github.com/SeanHeuc/Civ-Autoloader)
  para ESP32. La lista de versiones de la primera página se obtiene de GitHub,
  de la más nueva a la más antigua, y siempre se selecciona automáticamente la
  combinación más nueva (puedes cambiarla solo para esa vez; no se guarda, así
  que al abrirla de nuevo vuelve a la más nueva). La primera página también
  muestra la combinación instalada la vez anterior. Las
  descargas se verifican con el digest SHA-256 de la API de GitHub y el
  `SHA256SUMS` del zip. El firmware no viene incluido (su
  transporte LDN para ESP32 es GPL-3.0-only/AGPL-3.0; los textos de licencia
  están en `third_party/Civ-Autoloader/`). También puedes elegir el paquete
  manualmente.
- La página de instalación **sobrescribe la partida de Civ VII del usuario actual** sin copia
  automática. Usa un usuario aparte sin progreso. Borrar la partida restaura
  la consola y se puede reinstalar cuantas veces quieras.
- **kaiHEN no viene incluido**, pero el asistente descarga la versión elegida
  (las versiones oficiales de ouncebrew y del fork SeanHeuc/kaihen se mezclan
  de la más nueva a la más antigua; verificada con el digest SHA-256 de la
  API de GitHub) y la instala en
  una tarjeta SD extraíble. Una carpeta `kaihen/` existente se aparta con
  marca de tiempo; las unidades de sistema/red están bloqueadas. El formateo
  FAT32 está en la página de preparación de la SD, con confirmación explícita (borra toda la tarjeta).
- **prod.keys debe ser tuyo** (extraído de tu Switch 1). Solo se leen las
  cuatro claves LDN y se escriben en la partición de claves del ESP32; los
  valores nunca aparecen en pantalla, registros ni archivos, pero quedan
  **guardados en texto plano en el ESP32**. Borra la placa por completo antes
  de regalarla.
- Sin funciones de piratería, copias de juegos, volcado de NAND ni tickets.
- El instalador de exFAT no viene incluido, no se redistribuye ni se descarga
  automáticamente. Descarga tú mismo el adjunto de
  [AIO NX2 Local Updater v1.0.1](https://gbatemp.net/threads/updating-a-switch-2-to-23-0-1-from-a-modded-switch-1.686892/)
  en GBAtemp, extráelo y elige
  `SWITCH2_INSTALLER/SD_CARD/switch/nx2-exfat-installer.nro` como archivo
  desde esa carpeta en el asistente. El firmware de Nintendo y prod.keys nunca se incluyen,
  descargan ni descifran con esta herramienta.
- **Verificado en hardware real (2026-12-09/10, Switch 2 / 23.0.1 del
  desarrollador):** grabación del ESP32, preparación de la SD (incluido el
  formateo FAT32), instalación de la partida, arranque de kaiHEN (la carrera
  FS falló 4 veces → reinicio de la consola → éxito al 5.º intento;
  Civ-Autoloader es beta y la tasa de éxito es baja) y activación de exFAT por
  la ruta SD.

## Qué necesitas (por finalidad)

Lo que no diga «descarga automática» debes prepararlo tú. prod.keys y el
firmware de Switch 1/2 nunca se incluyen ni se descargan automáticamente.

**1. Grabación del ESP32 (página de grabación)**

- PC con Windows (tuyo)
- Placa ESP32-S3 **N16R8** (16MB de flash / 8MB de PSRAM OPI) y cable USB de datos (tuyos)
- prod.keys (tuyo, extraído de tu Switch 1; también se usa para exFAT)
- Zip oficial del paquete Civ-Autoloader para ESP32 (descarga automática o selección manual)

**2. Instalación SD / kaiHEN (páginas de preparación de la SD y de instalación)**

- Switch 2 con la versión del sistema 23.0.1 (tuya)
- Cartucho de Civ VII (versión de Switch 1, físico 1.0.0) (tuyo)
- Tarjeta microSD (tuya; una microSD FAT32 normal si exFAT aún no está activado)
- kaiHEN (descarga automática; se instala en la SD en la página de preparación de la SD)

**3. Activación de exFAT (opcional; se coloca en la página de archivos exFAT y se ejecuta en la página exFAT)**

- `nx2-exfat-installer.nro` de AIO NX2 Local Updater v1.0.1
  (lo aportas tú desde tu carpeta AIO descargada; nunca incluido/redistribuido/descargado automáticamente)
- prod.keys (tuyo, el mismo de arriba)
- Volcado del firmware de Switch 1 `nx1_fw/` (tuyo; no incluido ni descargado)
- Firmware 23.0.1 de Switch 2 `firmwares/NX2_23_0_1/` (tuyo, como archivos;
  no incluido ni descargado)
- Tarjeta microSD Express (tuya)

| Descarga | Archivo | Necesita |
| --- | --- | --- |
| Ligera | `CivSetupWizard-ESP32-v1.1.1-win-x64.zip` (~0,6 MB) | .NET 8 Desktop Runtime |
| Autónoma | `CivSetupWizard-ESP32-v1.1.1-win-x64-self-contained.zip` (~63 MB) | nada |

Ambos zip incluyen `third_party/Civ-Autoloader/` (licencias y avisos de
terceros). Ninguno contiene firmware ni kaiHEN.

## Uso

Descomprime y ejecuta `CivSetupWizard.exe`. En la página 1 eliges un
curso — instalación completa, o solo recolocación Express — junto con
las opciones que apliquen (ESP32 ya grabado, activación de exFAT sí/no,
ruta SD o FTP). El asistente muestra solo las páginas que tu curso
necesita: de 3 a 10 pasos, numerados en pantalla según tu curso, sin
páginas vacías de paso. Las páginas con requisitos muestran arriba una
barra con lo que aún falta. Las páginas, en el orden en que pueden
aparecer:

1. **Aviso / curso** — qué hace la herramienta y las advertencias; marca el
   consentimiento. En una instalación completa, esta página también
   recoge las opciones del curso: ESP32 ya grabado (salta la página de
   grabación), activación de exFAT sí/no y la ruta de colocación — SD o
   FTP (en la sección de detalle plegada). Si kaiHEN ya está instalado y
   solo quieres recolocarlo en una tarjeta Express, marca «Ya instalado:
   solo recolocar kaiHEN en la tarjeta Express» (se activa tras el
   consentimiento) y Siguiente salta a la página Express.
2. **Preparación** — lo que necesitas, agrupado por finalidad (arriba).
3. **Grabación** — elige el puerto COM (detección automática), el paquete
   oficial (descarga automática o manual) y prod.keys. Una lista muestra lo
   que falta. Se borran los rangos usados, se escriben las imágenes y el blob
   de claves y se verifica el MD5. Si la placa ya está grabada, puedes saltar
   este paso.
4. **Ajustes de la consola** — actualización automática OFF, envío de errores
   OFF y 90DNS (solo si la consola tiene un perfil de conexión Wi-Fi; si no
   tiene ninguno, no hace falta DNS). Incluye la explicación del punto de
   acceso sin conexión N-Hole del ESP32.
5. **Preparación de la SD** — descarga kaiHEN y lo instala en la SD (formateo
   FAT32 con confirmación explícita). La colocación del software casero y
   los archivos de exFAT sigue la ruta elegida en la página 1: **ruta SD**
   (predeterminada, recomendada: las apps que elijas en el diálogo de
   selección (búsqueda / filtro por categoría / seleccionar todo) se
   colocan junto con kaiHEN aquí, y los archivos de exFAT se colocan
   después en la página de archivos exFAT) o **ruta FTP** (las apps y los
   archivos de exFAT se envían después, en las páginas de aplicaciones y
   exFAT; requiere consola y PC en el AP N-Hole, o LAN doméstica con 90DNS).
6. **Archivos exFAT (opcional)** — ruta SD: elige **«Activar exFAT»** arriba
   para colocar el instalador de exFAT y sus archivos/carpetas (`prod.keys` /
   `nx1_fw/` / `firmwares/NX2_23_0_1/`) en la SD. Cada elemento es una fila
   de etiqueta + ruta + **Examinar…** (elige el instalador manualmente desde
   tu carpeta AIO descargada; nunca se descarga automáticamente). La página
   comprueba la propia tarjeta y muestra **○** (presente) / **×** (ausente)
   por elemento, antes y después de colocar; elegir un archivo no lo coloca:
   pulsa el botón de colocar. Elige «No activar / la consola ya tiene exFAT activado» para atenuar la
   página y continuar sin colocar (en una consola ya activada, recoloca en
   la página Express). La unidad elegida en la página de preparación de
   la SD se mantiene aquí. Ruta FTP: las mismas dos opciones arriba; aquí
   solo guía, la selección y el envío van en la página exFAT.
7. **Instalación** — inserta la SD preparada (una microSD normal muestra el
   aviso «solo microSD Express»; no es un fallo: pulsa HOME para cerrarlo y no
   formatees la tarjeta en la consola). Mantén la consola sin conexión (radio
   Wi-Fi encendida, pero no te unas a tu Wi-Fi doméstico), abre Civ VII →
   Multijugador → Inalámbrico → Crear partida → hospeda el lobby. Civ VII va
   muy lento sin conexión; es normal. Comprueba que «N-Hole» aparece en la
   lista Wi-Fi de un móvil/PC (si no, reconecta el USB o pulsa RST) y pulsa
   una vez el botón BOOT del ESP32. Cuando la consola muestre
   `Install finished`, cierra Civ VII por completo, reinícialo y elige Cargar
   partida para arrancar kaiHEN. Una pantalla roja `Failed` /
   `STATE IS SAFE TO RESTART` no es un fallo: cierra Civ VII por completo,
   reinicia y carga la partida otra vez (puede llevar varios intentos;
   reiniciar la consola ayuda). En la ruta SD puedes desenchufar el ESP32 tras
   `Install finished`; en la ruta FTP/N-Hole déjalo encendido hasta terminar
   el envío.
8. **Aplicaciones** (solo ruta FTP) — elige software de la lista (se
   actualiza sola al abrir la página de preparación de la SD o la de
   Express; aquí solo actualización manual; la lista solo usa internet
   del PC, no hace falta la IP de la Switch) y envíalo a `sdcard/switch`
   por el FTP de ounceshell (IP manual). En la ruta SD esta página no
   aparece; las apps se colocan en la página de preparación de la SD.
9. **exFAT (opcional)** — ruta SD: muestra lo colocado y los pasos en la
   consola. Ruta FTP: envía el instalador y los archivos acompañantes juntos.
   En la consola: activa el modo avión, abre nx2-exfat-installer desde hbmenu
   y elige en este orden:
   1. En **Available actions**, pulsa **[A] Install exFAT / Firmware from SD
      (100% offline)** (no elijas [X] LAN).
   2. Cuando pregunte **"Transfer OK! Apply now via the official updater?"**,
      pulsa **[A] Confirm** (no [B] Cancel).
   3. Cuando veas **"SUCCESS! BootImagePackageExFat flashed... Reboot
      Switch 2 to enable exFAT!"**, pulsa **[+] Exit** y reinicia la consola.
      No pulses [A] otra vez al volver al menú (muestra un error rojo
      `Receive failed` y confunde).
   Tras reiniciar, comprueba sin conexión que la microSD Express se reconoce.
   **Nota**: tras activar exFAT, al cambiar a la tarjeta microSD Express,
   copia TODO el contenido de la microSD usada en la instalación (`kaihen/`,
   `switch/`, `hbmenu.nro`, todo) a la tarjeta Express; si está vacía,
   kaiHEN no arrancará. Civ VII también puede tardar desde que arranca hasta
   que el menú responde; es normal, y el modo avión puede hacerlo un poco más rápido.
10. **Express (opcional)** — tras activar exFAT, vuelve a colocar solo el conjunto kaiHEN y las apps elegidas en la tarjeta microSD Express (exFAT, sin formatear) y verifica el contenido (○/×). Las apps se eligen con el mismo diálogo de selección que en la página de preparación de la SD (la misma lista y selecciones, actualizada automáticamente al abrirla); las apps elegidas se colocan en la misma acción. Una tarjeta Express vacía no puede arrancar kaiHEN; copiar a mano toda la microSD de instalación también funciona.
11. **Fin** — cómo arrancar a partir de ahora (Civ VII → Cargar partida →
   kaiHEN → mantén R en un juego para hbmenu; borra la partida para deshacer).

### Idioma y ajustes

- El idioma se detecta de Windows (japonés / español / chino / portugués /
  coreano; si
  no, inglés) y se puede cambiar con el menú desplegable de idioma del
  encabezado.
- Los ajustes y la caché están en `%APPDATA%\CivSetupWizard\`
  (`settings.json` — idioma, solo la ruta de prod.keys, ruta de colocación;
  `cache\` — paquetes descargados). Borrarlos no afecta a la consola ni a una
  placa ya grabada.

## Compilación

```bash
dotnet build src/CivSetupWizard/CivSetupWizard.csproj -c Release
dotnet run --project tests/CivSetup.Core.Tests/CivSetup.Core.Tests.csproj -c Release
```

## Créditos

- [Civ-Autoloader](https://github.com/SeanHeuc/Civ-Autoloader) (SeanHeuc) —
  instalador ESP32 y partida del autoloader. Avisos de licencia en
  `third_party/Civ-Autoloader/`.
- kaiHEN (fork de SeanHeuc) — el HEN en la consola.
- [AIO NX2 Local Updater](https://gbatemp.net/threads/updating-a-switch-2-to-23-0-1-from-a-modded-switch-1.686892/)
  (JmpCallPoo) — origen del instalador de exFAT (nx2-exfat-installer.nro).
- CivSwitch / CivSwitchFS (Gezine) — el mecanismo original en el que se basa.

## Licencia

GPL-2.0. Consulta [LICENSE](LICENSE).

Esta herramienta no es una herramienta oficial de ninguno de esos proyectos.

## Descargo de responsabilidad

Es una herramienta auxiliar con fines educativos/de investigación. El autor no
responde de ningún daño causado por su uso. No se pretende infringir marcas ni
derechos de autor de Nintendo ni de ningún titular, y no contiene ninguna
función para obtener o distribuir copias de juegos.
