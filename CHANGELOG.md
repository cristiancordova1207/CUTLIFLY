# Changelog

Todas las versiones siguen [Versionado Semántico](https://semver.org/lang/es/).

## [1.9.0] - 2026-12-23

### Added
- **Colores** en el panel de resolución estirada (`Ctrl + ↓`), para la pantalla elegida y al momento mientras arrastras:
  - **Saturación**, **brillo**, **contraste** y **tono** con el driver de AMD (lo mismo que Adrenalin; se mantiene hasta que lo cambies).
  - **Gamma** (0.6–1.6) con cualquier tarjeta: aclara u oscurece las sombras. Se recuerda por pantalla y se vuelve a poner al abrir CUTLIFY y tras cambiar de resolución.
  - **Restablecer** deja los colores normales de esa pantalla.
- La lista de pantallas muestra el nombre del monitor.

## [1.8.0] - 2026-12-21

### Added
- **Resolución estirada** (`Ctrl + ↓`): un panel pequeño para jugar estirado (Roblox, Fortnite, CS…). Eliges la **pantalla** y la **resolución** (1440×1080, 1280×1024, 1280×960, 1024×768 o cualquiera que admita tu monitor, con sus Hz) y se aplica con escalado «estirar», sin barras negras.
  - Tras aplicar, 15 s para pulsar **Mantener**: si la pantalla se queda en negro, se revierte sola.
  - **Restaurar** vuelve a la resolución normal; al reiniciar el PC también vuelve sola.
  - Recuerda la pantalla y la resolución. Atajo configurable en Ajustes → Atajos.
- «Resolución estirada…» en el menú **Nuevo** y en la bandeja.

## [1.7.1] - 2026-12-14

### Changed
- El panel de descargas solo pega un enlace **recién copiado**: el que ya usaste no vuelve a aparecer al abrirlo (se abre vacío). No se guarda ningún enlace en disco.

## [1.7.0] - 2026-12-14

### Added
- **Descargas rápidas** (`Ctrl + ↑`): un panel pequeño junto al cursor. Si tienes un enlace copiado se pega solo y se analiza al instante (o con el botón **Analizar**, en Ajustes → Atajos). Muestra miniatura, título, canal, vistas, fecha y duración.
  - **Vídeo**: Máxima, 4K, 1440p, 1080p, 720p… con resolución, fps y tamaño aproximado; MP4 (H.264, listo para Premiere), MKV o WEBM; subtítulos.
  - **Audio**: MP3, M4A, OPUS, FLAC o WAV a la máxima calidad.
  - **Miniatura** a la máxima resolución, en JPG.
  - Progreso con velocidad y tiempo restante, cancelar, «Mostrar en la carpeta» y carpeta configurable (`Documentos\CUTLIFY\Descargas`). Recuerda tus últimas opciones.
  - Mismo motor que FLUX (yt-dlp + ffmpeg): YouTube, TikTok, Instagram, X, Facebook, Twitch, Vimeo, SoundCloud y más de mil sitios. Usa el yt-dlp de FLUX si está instalado; si no, `winget install yt-dlp.yt-dlp`.
- «Descargar…» en el menú **Nuevo** y en la bandeja.
- Posición del panel en Configuración → Atajos: junto al cursor o centrado en la pantalla 1, 2…

### Changed
- Barras de desplazamiento finas con los colores del tema en todo CUTLIFY (sin las grises de Windows con flechas).

## [1.6.0] - 2026-11-06

### Added
- **Editor de audio** (el de MicLY): cortes (`S`/`X`), borrar clip (`A`), cerrar hueco (`D`), recortar (`Q`/`W`), mover clips (`←`/`→`), fades con los cuadritos de las esquinas, volumen por clip, 16 **efectos de voz** que se arrastran a un clip, guardar / guardar copia en WAV y exportar a Premiere Pro.
- **Editor de vídeo** (el de CaptLY): los mismos cortes, huecos, fades y volumen, con miniaturas y onda del audio; exporta un MP4 (codificador por hardware si lo hay) o un proyecto para Premiere Pro. Necesita ffmpeg (`winget install Gyan.FFmpeg`).
- Botón **Editar** en las grabaciones de audio y vídeo, acción **Editar** en el aviso al terminar de grabar, y **Nuevo → Editor de audio / Editor de vídeo**. Desde el editor de audio se abre la grabadora.
- Los editores usan los colores y la fuente del tema activo de CUTLIFY.

### Changed
- Las Releases oficiales se publican aunque no haya firma digital configurada, para que CUTLIFY se actualice solo.

## [1.5.0] - 2026-11-02

### Added
- **Modo Texto**: botón en la barra de captura, en «Nuevo» y en el selector de modo. Seleccionas una zona y su texto queda en el portapapeles, sin crear una captura.

### Changed
- **Extraer texto** del editor también copia el texto al portapapeles.

## [1.4.0] - 2026-11-02

### Added
- **Transcribir imagen** (Ajustes → Capturas): al hacer una captura, su texto queda en el portapapeles en lugar de la imagen. Si no hay texto, la imagen se queda como estaba. Sin internet, con el OCR de Windows.

## [1.3.0] - 2026-10-14

### Added
- **Temas**: Clásico, Cozy (cálido, bordes muy redondeados y animaciones elásticas «esponjosas»), Pixel art (esquinas rectas, contornos y sombras duras, animaciones a saltos), Retro (70–80 de día, synthwave de noche) y Minimalista (sin sombras ni animaciones). Cada estilo tiene modo claro y noche, y se puede seguir el modo de Windows. Fuentes incluidas: Nunito, Pixelify Sans y VT323 (OFL).
- Editor: **Flecha** como herramienta propia; **Formas** reúne rectángulo, círculo y línea.

### Changed
- Grabación recuerda su último modo (rectángulo, ventana, pantalla…) por separado de la captura, también para el atajo y la bandeja; la ventana principal recuerda la pestaña Captura / Grabación / Audio.
- Seleccionar **Audio** abre directamente la grabadora de audio.

### Fixed
- **Esc** cancela siempre la selección y la cuenta regresiva aunque la capa no tenga el foco del teclado (p. ej. con un juego en primer plano); Enter confirma en el modo de ajuste.

## [1.2.0] - 2026-10-14

### Added
- **Grabadora de audio multipista**: pistas de micrófono, escritorio (todo el sonido del PC) y aplicaciones concretas (process loopback de Windows 11: p. ej. solo Spotify). Pistas sincronizadas en WAV + mezcla en M4A (AAC), MP3 o WAV; volumen y silencio por pista en la mezcla; medidores de nivel; pausa.
- Atajo global `Win + Shift + A` para iniciar/detener la grabación de audio (configurable); acceso desde «Nuevo», el selector Captura/Grabación/Audio y la bandeja.
- Las grabaciones de audio aparecen en el historial con miniatura de forma de onda, reproducción, detalles de pistas y filtro «Audio»; guardar copia la mezcla y las pistas a `Documentos\CUTLIFY\Audio`.
- Arrastrar y soltar archivos de audio (MP3, M4A, WAV…).

### Changed
- Las Releases y el actualizador usan este repositorio (`cristiancordova1207/CUTLIFLY`).

## [1.1.0] - 2026-10-04

### Changed
- Nombre oficial: **CUTLIFY** (ejecutable `CUTLIFY.exe`, instalador `CUTLIFY-Setup.exe`, datos en `%LOCALAPPDATA%\CUTLIFY`).
- Capturas y grabaciones guardadas en `Documentos\CUTLIFY\Capturas` y `\Grabaciones` (configurables, con opción de mover los archivos existentes); temporales en `%LOCALAPPDATA%\CUTLIFY\Temporales`.
- «Guardar» guarda directamente con nombre organizado (`Captura_2026-10-04_14-32-18.png`); «Guardar como» pide formato y ubicación.
- Software propietario y gratuito: licencia propia (borrador pendiente de revisión legal) y avisos de terceros; el código fuente es privado.
- Las Releases oficiales se publican en un repositorio público solo de binarios y únicamente si están firmadas.

### Added
- Calidad de grabación: perfiles, resolución (hasta 4K), 30–240 FPS limitados a la frecuencia real del monitor, codecs H.264/HEVC/AV1 según disponibilidad, calidad y bitrate automático o manual. Predeterminado: 1080p · 30 FPS · H.264 · bitrate automático · audio activado.
- Audio del sistema y micrófono mezclados en una pista AAC sincronizada, con dispositivos, prueba de micrófono, medidor de nivel y consentimiento propio.
- Estadísticas reales de grabación (FPS reales, fotogramas perdidos) y resaltado de clics.
- Historial con estados: Disponible, Eliminada, Expirada, No guardada y Grabación incompleta; miniaturas independientes en `Thumbnails`; «Quitar del historial» y «Limpiar historial» (no borran archivos); filtros por estado.
- Captura de forma libre, todas las pantallas, selector de color HEX/RGB, lupa, bloqueo de proporciones, mover con Espacio y ajuste previo opcional.
- Retraso de 1 y 2 s con cuenta regresiva visual; repetir captura con Alt + N.
- Editor: guardar como, opacidad, colores recientes y selector de color; OCR local («Extraer texto»).
- Pausa temporal de atajos desde la bandeja; Configuración → Privacidad y Diagnóstico; detalles de cada archivo.
- Firma digital en GitHub Actions con proveedor intercambiable (OV/EV o Azure Artifact Signing), verificación de firmas y SHA-256 de los archivos firmados.
- Desinstalador que pregunta si conservar configuración, historial y archivos.

### Fixed
- Grabaciones interrumpidas por un cierre inesperado se detectan al iniciar y se registran como «Grabación incompleta».

## [1.0.0] - 2026-10-04

### Initial release
- Capturas, grabación MP4, portapapeles, temporales con caducidad, historial, editor, atajos globales, bandeja, instalador, GitHub Actions y actualizador con verificación SHA-256.
