# Tweaks y Debloat — Auditoría Técnica

Este documento revisa **todos** los ajustes del catálogo `TweakCatalog` (registros, servicios, tareas, comandos, paquetes AppX), incluida la sección Red/Latencia y Debloat. Cada entrada incluye: cambio exacto, valor previo/defecto, builds y ediciones soportadas, beneficio real y evidencia, efectos colaterales, método de reversión, nivel de riesgo y veredicto.

## Convenciones

- **Id**: identificador único del ajuste (clave de respaldo y detección).
- **Riesgo**: Seguro / Moderado / Avanzado (según `RiskLevel` en el código).
- **Reversible**: `true` si el código guarda y puede restaurar el valor previo; `false` si la eliminación es permanente (AppX desinstalado, servicios borrados, etc.).
- **Detección**: `Detect` devuelve `true` (aplicado), `false` (no aplicado) o `null` (no determinable / no presente en el equipo).
- **Backup**: todos los `RegToggle` hacen backup de cada valor de registro antes de escribir; el revert restaura los valores originales, no asumidos de Windows.

---

## 1. Privacidad

### privacy.advertising_id — Desactivar ID de publicidad

| Campo | Valor |
|---|---|
| Cambio | `HKCU\Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo\Enabled = 0` (DWORD) |
| Valor por defecto | `1` (habilitado) |
| Builds/ediciones | Win10 y Win11, todas las ediciones, cualquier usuario |
| Beneficio | Evita que aplicaciones usen el identificador publicitario para anuncios personalizados. Reduce huella de seguimiento de Microsoft y partners. |
| Efectos colaterales | Los anuncios pueden ser menos relevantes; ninguna función del sistema se rompe. |
| Reversión | Restaura `Enabled = 1` (valor previo guardado en backup) |
| Riesgo | Seguro |
| Veredicto | **Keep** |

### privacy.tailored_experiences — Desactivar experiencias personalizadas

| Campo | Valor |
|---|---|
| Cambio | `HKCU\Software\Microsoft\Windows\CurrentVersion\Privacy\TailoredExperiencesWithDiagnosticDataEnabled = 0` |
| Valor por defecto | `1` (habilitado) |
| Builds/ediciones | Win10 y Win11 |
| Beneficio | Desactiva sugerencias y experiencias basadas en datos de diagnóstico. |
| Efectos colaterales | Ninguno crítico. |
| Reversión | Restaura valor previo |
| Riesgo | Seguro |
| Veredicto | **Keep** |

### privacy.activity_history — Desactivar publicación de historial de actividad

| Campo | Valor |
|---|---|
| Cambio | `HKLM\SOFTWARE\Policies\Microsoft\Windows\System\PublishUserActivities = 0` (DWORD) |
| Valor por defecto | Ausente / `1` (publicación habilitada) |
| Builds/ediciones | Requiere directivas de grupo (Pro/Enterprise). En Home la clave puede no tener efecto. |
| Beneficio | Impide publicar actividades del usuario al historial de actividades de Microsoft. Mantiene portapapeles funcional. |
| Efectos colaterales | En Windows Home puede no aplicarse sin editor de directivas locales. |
| Reversión | Restaura valor previo o elimina la clave |
| Riesgo | Seguro |
| Veredicto | **Keep** (verificar efecto en Home) |

### privacy.feedback_frequency — Desactivar solicitudes de comentarios

| Campo | Valor |
|---|---|
| Cambio | `HKCU\Software\Microsoft\Siuf\Rules\NumberOfSIUFInPeriod = 0` |
| Valor por defecto | Ausente (Windows pregunta periódicamente) |
| Builds/ediciones | Win10 y Win11 |
| Beneficio | Reduce notificaciones de Feedback Hub / SIUF. |
| Efectos colaterales | Ninguno. El usuario sigue puede abrir Feedback Hub manualmente. |
| Reversión | Restaura valor previo |
| Riesgo | Seguro |
| Veredicto | **Keep** |

### privacy.consumer_features — Desactivar sugerencias y apps promocionadas

| Campo | Valor |
|---|---|
| Cambio | `HKLM\...\CloudContent\DisableWindowsConsumerFeatures = 1` + `HKLM\...\PushToInstall\DisablePushToInstall = 1` |
| Valor por defecto | `0` o ausente |
| Builds/ediciones | Win10 y Win11; requiere directivas (HKLM) |
| Beneficio | Evita instalación/recomendación automática de contenido de consumo y PushToInstall. |
| Efectos colaterales | Algunas recomendaciones de Store desaparecen. |
| Reversión | Restaura valores previos |
| Riesgo | Seguro |
| Veredicto | **Keep** |

### privacy.bing_search — Desactivar búsqueda web/Bing en Inicio

| Campo | Valor |
|---|---|
| Cambio | `HKCU\...\Explorer\DisableSearchBoxSuggestions = 1` + `HKCU\...\Search\BingSearchEnabled = 0` |
| Valor por defecto | `0` / `1` (habilitadas) |
| Builds/ediciones | Win10 y Win11 |
| Beneficio | Limita resultados web en el menú Inicio; búsqueda local de archivos no afectada. |
| Efectos colaterales | El menú Inicio ya no muestra resultados web. |
| Reversión | Restaura valores previos |
| Riesgo | Seguro |
| Veredicto | **Keep** |

### privacy.tips_and_suggestions — Desactivar sugerencias y consejos de Windows

| Campo | Valor |
|---|---|
| Cambio | Seis valores en `HKCU\...\ContentDeliveryManager` (`SubscribedContent-*`, `SoftLandingEnabled`, `SilentInstalledAppsEnabled`, `OemPreInstalledAppsEnabled`, `PreInstalledAppsEnabled`, `ContentDeliveryAllowed`) = 0 |
| Valor por defecto | `1` |
| Builds/ediciones | Win10 y Win11 |
| Beneficio | Reduce tips, sugerencias, apps preinstaladas silenciosas y contenido recomendado. |
| Efectos colaterales | Puede silenciar apps OEM preinstaladas. |
| Reversión | Restaura valores previos |
| Riesgo | Seguro |
| Veredicto | **Keep** |

### privacy.start_suggestions — Desactivar recomendaciones en Inicio (Win11 22H2+)

| Campo | Valor |
|---|---|
| Cambio | `HKCU\...\Explorer\Advanced\Start_IrisRecommendations = 0` + `HKLM\...\Explorer\HideRecommendedSection = 1` |
| Min build | 22621 (22H2) |
| Builds/ediciones | Win11 22H2+ |
| Beneficio | Reduce elementos recomendados en el menú Inicio de Win11. |
| Efectos colaterales | Solo Win11 22H2+. |
| Reversión | Restaura valores previos |
| Riesgo | Seguro |
| Veredicto | **Keep** |

### privacy.search_highlights — Desactivar aspectos destacados de búsqueda

| Campo | Valor |
|---|---|
| Cambio | `HKCU\...\SearchSettings\IsDynamicSearchBoxEnabled = 0` |
| Valor por defecto | `1` |
| Builds/ediciones | Win10 y Win11 |
| Beneficio | Desactiva contenido destacado/dinámico en el cuadro de búsqueda. |
| Efectos colaterales | Ninguno crítico. |
| Reversión | Restaura valor previo |
| Riesgo | Seguro |
| Veredicto | **Keep** |

### privacy.lock_screen_tips — Desactivar datos curiosos en pantalla de bloqueo

| Campo | Valor |
|---|---|
| Cambio | Dos valores en `HKCU\...\ContentDeliveryManager` (`RotatingLockScreenOverlayEnabled`, `SubscribedContent-338387Enabled`) = 0 |
| Valor por defecto | `1` |
| Builds/ediciones | Win10 y Win11 |
| Beneficio | Evita contenido/tips en la pantalla de bloqueo. |
| Efectos colaterales | Ninguno. |
| Reversión | Restaura valores previos |
| Riesgo | Seguro |
| Veredicto | **Keep** |

### privacy.delivery_optimization — Limitar Delivery Optimization

| Campo | Valor |
|---|---|
| Cambio | `HKLM\...\DeliveryOptimization\DODownloadMode = 0` |
| Valor por defecto | `1` o `2` (HTTP mixed / HTTP con peers locales) |
| Builds/ediciones | Win10 y Win11 |
| Beneficio | Evita compartir actualizaciones descargadas con otros PCs por Internet (modo solo HTTP/0). Ahorra ancho de banda subida. |
| Efectos colaterales | Las actualizaciones solo se descargan de Microsoft, no de otros PCs locales. |
| Reversión | Restaura valor previo |
| Riesgo | Seguro |
| Veredicto | **Keep** |

### privacy.windows_ai — Desactivar Copilot y Click to Do (Win11 23H2+)

| Campo | Valor |
|---|---|
| Cambio | `HKLM\...\WindowsCopilot\TurnOffWindowsCopilot = 1` + `HKLM\...\WindowsAI\DisableClickToDo = 1` |
| Min build | 22631 (23H2) |
| Builds/ediciones | Win11 23H2+; requiere directivas (HKLM) |
| Beneficio | Desactiva Copilot y Click to Do mediante directiva. |
| Efectos colaterales | Copilot no disponible; no afecta otras funciones de Windows. |
| Reversión | Restaura valores previos |
| Riesgo | Seguro |
| Veredicto | **Keep** |

### privacy.recall — Desactivar Recuerdos (Recall) de Windows (24H2+)

| Campo | Valor |
|---|---|
| Cambio | `HKLM\...\WindowsAI\DisableAIDataAnalysis = 1` |
| Min build | 26100 (24H2) |
| Builds/ediciones | Win11 24H2+; solo equipos con Recall disponible |
| Beneficio | Impide que Windows guarde capturas periódicas de pantalla para Recall. |
| Efectos colaterales | No afecta Copilot, historial del portapapeles ni búsqueda. |
| Reversión | Restaura valor previo |
| Riesgo | Seguro |
| Veredicto | **Keep** |

### privacy.oobe — Omitir pantallas de privacidad en cuentas nuevas

| Campo | Valor |
|---|---|
| Cambio | `HKLM\...\OOBE\DisablePrivacyExperience = 1` |
| Valor por defecto | Ausente / `0` |
| Builds/ediciones | Win10 y Win11; requiere directivas (HKLM) |
| Beneficio | Evita pantallas de privacidad al crear cuenta local o OOBE. |
| Efectos colaterales | El usuario no ve opciones de privacidad durante la configuración inicial. |
| Reversión | Restaura valor previo |
| Riesgo | Seguro |
| Veredicto | **Keep** |

### privacy.spotlight_suggestions — Bloquear Spotlight y sugerencias de terceros / WebApps

| Campo | Valor |
|---|---|
| Cambio | `HKCU\...\CloudContent\DisableWindowsSpotlightFeatures = 1` + `DisableThirdPartySuggestions = 1` |
| Valor por defecto | `0` o ausente |
| Builds/ediciones | Win10 y Win11 |
| Beneficio | Bloquea Windows Spotlight y sugerencias de apps patrocinadas de terceros. |
| Efectos colaterales | Spotlight no muestra imágenes dinámicas de bloqueo. |
| Reversión | Restaura valores previos |
| Riesgo | Seguro |
| Veredicto | **Keep** |

### privacy.allow_telemetry_1 — Limitar telemetría AllowTelemetry

| Campo | Valor |
|---|---|
| Cambio | `HKLM\...\DataCollection\AllowTelemetry = 1` (Básico) |
| Valor por defecto | `3` (Completo) o `1` (Básico, según edición) |
| Builds/ediciones | Win10 y Win11; Home no permite cambiar este valor sin directivas |
| Beneficio | Reduce nivel de datos enviados a Microsoft. |
| Efectos colaterales | Algunos diagnósticos menos detallados; Windows Update sigue funcionando. |
| Reversión | Restaura valor previo |
| Riesgo | Seguro |
| Veredicto | **Keep** |

---

## 2. Rendimiento

### perf.menu_delay — Reducir retardo de menús

| Campo | Valor |
|---|---|
| Cambio | `HKCU\Control Panel\Desktop\MenuShowDelay = "100"` (String) |
| Valor por defecto | `"400"` |
| Builds/ediciones | Win10 y Win11, cualquier usuario |
| Beneficio | Disminuye el retraso al mostrar menús; sensación más ágil. Subjetiva pero perceptible. |
| Efectos colaterales | Ninguno. |
| Reversión | Restaura `"400"` |
| Riesgo | Seguro |
| Veredicto | **Keep** |

### perf.transparency — Desactivar efectos de transparencia

| Campo | Valor |
|---|---|
| Cambio | `HKCU\...\Themes\Personalize\EnableTransparency = 0` |
| Valor por defecto | `1` |
| Builds/ediciones | Win10 y Win11 (solo desde cierta build) |
| Beneficio | Reduce efectos acrílico/transparencia; mejora respuesta en equipos modestos. |
| Efectos colaterales | Cambio visual; ninguna funcionalidad se rompe. |
| Reversión | Restaura `1` |
| Riesgo | Seguro |
| Veredicto | **Keep** |

### perf.background_apps — Limitar apps en segundo plano (usuario)

| Campo | Valor |
|---|---|
| Cambio | `HKCU\...\BackgroundAccessApplications\GlobalUserDisabled = 1` |
| Valor por defecto | `0` |
| Builds/ediciones | Win10 y Win11; solo usuario actual (HKCU) |
| Beneficio | Reduce ejecución en segundo plano de apps UWP del usuario actual. |
| Efectos colaterales | Apps UWP pueden no recibir notificaciones ni actualizar contenido en segundo plano. |
| Reversión | Restaura `0` |
| Riesgo | Moderado |
| Veredicto | **Make opt-in** — puede romper notificaciones de apps UWP (correo, calendario, mensajería). El usuario debe saberlo. |

### perf.startup_delay — Desactivar retraso de inicio de apps

| Campo | Valor |
|---|---|
| Cambio | `HKCU\...\Explorer\Serialize\StartupDelayInMSec = 0` |
| Valor por defecto | Ausente (Windows aplica retraso artificial) |
| Builds/ediciones | Win10 y Win11 |
| Beneficio | Elimina el retraso artificial al iniciar aplicaciones tras el arranque. |
| Efectos colaterales | Ninguno crítico. |
| Reversión | Elimina la clave |
| Riesgo | Seguro |
| Veredicto | **Keep** |

### perf.power_throttling — Desactivar Power Throttling

| Campo | Valor |
|---|---|
| Cambio | `HKLM\...\Power\PowerThrottling\PowerThrottlingOff = 1` |
| Valor por defecto | `0` o ausente |
| Builds/ediciones | Win10 y Win11; HKLM (requiere admin) |
| Beneficio | Evita que Windows limite frecuencia de procesos en segundo plano. Mejora consistencia en cargas sostenidas. |
| Efectos colaterales | Mayor consumo de CPU en procesos en segundo plano; impacto menor en batería de portátiles. |
| Reversión | Restaura `0` |
| Riesgo | Seguro |
| Veredicto | **Keep** |

### perf.disable_memory_compression — Desactivar compresión de memoria

| Campo | Valor |
|---|---|
| Cambio | `HKLM\...\Memory Management\DisableMemoryCompression = 1` |
| Valor por defecto | `0` |
| Builds/ediciones | Win10 y Win11; HKLM |
| Beneficio | Reduce uso de CPU por compresión de memoria. |
| Efectos colaterales | Si la RAM se llena, Windows pagina más al disco; pueden aparecer tirones. Solo recomendado con RAM de sobra. |
| Reversión | Restaura `0` |
| Riesgo | Moderado |
| Veredicto | **Make opt-in** — advertencia clara requerida: "solo con RAM de sobra; revierte si empeora". |

### perf.browser_background — Desactivar Edge y Chrome en segundo plano

| Campo | Valor |
|---|---|
| Cambio | Directivas de Edge y Chrome: `StartupBoostEnabled = 0`, `BackgroundModeEnabled = 0` (HKLM) |
| Valor por defecto | `1` o ausente |
| Builds/ediciones | Win10 y Win11; requiere que estén instalados Edge/Chrome |
| Beneficio | Impide inicio anticipado y ejecución en segundo plano de navegadores. Reduce RAM y procesos. |
| Efectos colaterales | El navegador puede abrir algo más lento; notificaciones push pueden demorar. |
| Reversión | Restaura valores previos |
| Riesgo | Seguro |
| Veredicto | **Keep** |

### perf.win32_priority — Prioridad de primer plano (Win32PrioritySeparation)

| Campo | Valor |
|---|---|
| Cambio | `HKLM\...\PriorityControl\Win32PrioritySeparation = 0x26 / 0x2A / 0x16` |
| Valor por defecto | `2` (0x02) |
| Builds/ediciones | Win10 y Win11; HKLM |
| Beneficio | Favorece al proceso en primer plano. Presets: 0x26 estándar, 0x2A competitivo/híbrido, 0x16 refuerzo medio. |
| Efectos colaterales | Cambia comportamiento del scheduler; puede afectar procesos en segundo plano. |
| Reversión | Restaura valor previo |
| Riesgo | Moderado |
| Veredicto | **Make opt-in** — cambio de scheduler del sistema; el usuario debe elegir preset conscientemente. |

### perf.svchost_split_threshold — Consolidar procesos de servicio

| Campo | Valor |
|---|---|
| Cambio | `HKLM\Control\SvcHostSplitThresholdInKB = RAM total del equipo` |
| Valor por defecto | Valor por defecto de Windows (varía) |
| Builds/ediciones | Win10 y Win11; requiere reinicio |
| Beneficio | Agrupa servicios en menos procesos svchost.exe; reduce cambios de contexto y huella de memoria. |
| Efectos colaterales | Ninguno crítico. Requiere reinicio. |
| Reversión | Restaura valor previo; requiere reinicio |
| Riesgo | Seguro |
| Veredicto | **Keep** |

### perf.hibernation_off — Desactivar hibernación (liberar hiberfil.sys)

| Campo | Valor |
|---|---|
| Cambio | `powercfg /h off` + `HKLM\...\Power\HibernateEnabled = 0` |
| Valor por defecto | `1` (habilitado) |
| Builds/ediciones | Win10 y Win11; requiere admin |
| Beneficio | Libera varios GB de SSD (hiberfil.sys). |
| Efectos colaterales | También desactiva Inicio rápido (Fast Startup). En portátiles impide hibernar al quedarse sin batería. |
| Reversión | `powercfg /h on` + restaurar registro |
| Riesgo | Moderado |
| Veredicto | **Make opt-in** — advertencia sobre portátiles y pérdida de hibernación. |

### perf.memory_integrity_off — Desactivar integridad de memoria (HVCI)

| Campo | Valor |
|---|---|
| Cambio | `HKLM\...\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity\Enabled = 0` |
| Valor por defecto | `1` |
| Builds/ediciones | Win10 y Win11; requiere reinicio; puede estar bloqueado por UEFI/directiva |
| Beneficio | Puede recuperar rendimiento en juegos/apps que usan virtualización. |
| Efectos colaterales | Reduce protección frente a controladores maliciosos. Afecta Hyper-V, WSL2, VMs. |
| Reversión | Restaura `1`; requiere reinicio |
| Riesgo | Avanzado |
| Veredicto | **Make opt-in** — advertencia clara sobre seguridad, Hyper-V, WSL2, UEFI. |

### perf.search_indexing_pause — Pausar indexación de Windows Search

| Campo | Valor |
|---|---|
| Cambio | `HKLM\...\Services\WSearch\Start = 3` (Manual) + detener servicio |
| Valor por defecto | `2` (Automatic) |
| Builds/ediciones | Win10 y Win11 |
| Beneficio | Detiene actividad de CPU/disco de indexación. |
| Efectos colaterales | Búsqueda de Inicio puede tardar más o no encontrar archivos hasta reactivar. |
| Reversión | Restaura tipo de inicio e inicia servicio |
| Riesgo | Avanzado |
| Veredicto | **Make opt-in** — afecta funcionalidad de búsqueda del sistema. |

---

## 3. Gaming

### gaming.game_mode — Activar Modo Juego

| Campo | Valor |
|---|---|
| Cambio | `HKCU\...\GameBar\AutoGameModeEnabled = 1` + `AllowAutoGameMode = 1` |
| Valor por defecto | `0` o ausente |
| Builds/ediciones | Win10 y Win11; HKCU |
| Beneficio | Prioriza recursos en juegos. |
| Efectos colaterales | Ninguno crítico. |
| Reversión | Restaura valores previos |
| Riesgo | Seguro |
| Veredicto | **Keep** |

### gaming.disable_game_dvr — Desactivar Game DVR / captura en segundo plano

| Campo | Valor |
|---|---|
| Cambio | `HKCU\...\GameConfigStore\GameDVR_Enabled = 0` + `HKCU\...\GameDVR\AppCaptureEnabled = 0` + `HKLM\...\GameDVR\AllowGameDVR = 0` |
| Valor por defecto | `1` |
| Builds/ediciones | Win10 y Win11 |
| Beneficio | Reduce uso de recursos y micro-tirones al desactivar grabación automática. Game Bar sigue disponible. |
| Efectos colaterales | No se pueden grabar clips automáticamente con Win+G; Game Bar sigue funciona manualmente. |
| Reversión | Restaura valores previos |
| Riesgo | Seguro |
| Veredicto | **Keep** |

### gaming.hags — Programación de GPU acelerada por hardware (HAGS)

| Campo | Valor |
|---|---|
| Cambio | `HKLM\...\GraphicsDrivers\HwSchMode = 2` |
| Valor por defecto | `1` o ausente |
| Builds/ediciones | Win10 y Win11; requiere reinicio |
| Beneficio | Puede mejorar latencia en algunos sistemas. |
| Efectos colaterales | En algunos juegos provoca micro-tirones o menos FPS. |
| Reversión | Restaura valor previo; requiere reinicio |
| Riesgo | Moderado |
| Veredicto | **Make opt-in** — comportamiento variable según hardware; no incluir en perfiles de un clic. |

### gaming.windowed_optimizations — Activar optimizaciones para juegos en ventana (Win11)

| Campo | Valor |
|---|---|
| Cambio | `HKCU\...\DirectX\UserGpuPreferences\DirectXUserGlobalSettings` (añade `SwapEffectUpgradeEnable=1`) |
| Valor por defecto | Ausente o sin esa opción |
| Min build | 22000 (Win11) |
| Builds/ediciones | Win11 |
| Beneficio | Modelo de presentación flip para DX10/11 en ventana; reduce latencia, habilita VRR/Auto HDR. |
| Efectos colaterales | Algunos juegos antiguos pueden comportarse peor. |
| Reversión | Restaura valor previo |
| Riesgo | Seguro |
| Veredicto | **Keep** |

### gaming.mouse_acceleration — Desactivar aceleración del mouse (EPP)

| Campo | Valor |
|---|---|
| Cambio | `HKCU\Control Panel\Mouse\MouseSpeed = "0"`, `MouseThreshold1 = "0"`, `MouseThreshold2 = "0"` |
| Valor por defecto | `"1"`, `"6"`, `"10"` |
| Builds/ediciones | Win10 y Win11; HKCU |
| Beneficio | Mejora consistencia de entrada en juegos; preferencia personal. |
| Efectos colaterales | Cambio de sensibilidad del ratón en escritorio; reversible. |
| Reversión | Restaura valores previos |
| Riesgo | Seguro |
| Veredicto | **Keep** |

### gaming.usb_input_power_off — Evitar suspensión de periféricos USB/HID

| Campo | Valor |
|---|---|
| Cambio | D3/`EnhancedPowerManagementEnabled=0` en dispositivos USB/HID (vía `UsbPowerTuningService`) |
| Valor por defecto | Habilitado (permite suspensión) |
| Builds/ediciones | Win10 y Win11; requiere admin |
| Beneficio | Evita retardo al despertar y microcortes en ratón, teclado, mando. |
| Efectos colaterales | Puede requerir reconectar periférico o reiniciar. |
| Reversión | Restaura valores originales de cada dispositivo |
| Riesgo | Seguro |
| Veredicto | **Keep** |

### gaming.usb_selective_suspend — Desactivar suspensión selectiva USB (AC)

| Campo | Valor |
|---|---|
| Cambio | Plan de energía AC: `48e6b7a6-50f5-4782-a5d4-53bb8f07e226 = 0` (Disabled) |
| Valor por defecto | Habilitado |
| Builds/ediciones | Win10 y Win11; solo perfil AC |
| Beneficio | Reduce microcortes en ratones, teclados, DACs USB. |
| Efectos colaterales | Solo AC; batería de portátiles no afectada. |
| Reversión | Restaura valor original del plan |
| Riesgo | Moderado |
| Veredicto | **Keep** |

### gaming.pcie_aspm_off — Desactivar ahorro de energía PCIe ASPM (AC)

| Campo | Valor |
|---|---|
| Cambio | Plan de energía AC: `ee12f906-d277-404b-b6da-e5fa1a576df5 = 0` (Off) |
| Valor por defecto | Habilitado |
| Builds/ediciones | Win10 y Win11; solo perfil AC |
| Beneficio | Evita estados de latencia L0s/L1 en GPU y SSD NVMe bajo cargas variables. |
| Efectos colaterales | Mayor consumo en AC; solo perfil AC. |
| Reversión | Restaura valor original del plan |
| Riesgo | Moderado |
| Veredicto | **Keep** |

### gaming.fse_off — Desactivar optimizaciones de pantalla completa (FSE)

| Campo | Valor |
|---|---|
| Cambio | `HKCU\...\GameConfigStore\GameDVR_FSEBehaviorMode = 2`, `GameDVR_HonorUserFSEBehaviorMode = 1`, `GameDVR_DXGIHonorFSEWindowsCompatible = 1` |
| Valor por defecto | `0` |
| Builds/ediciones | Win10 y Win11; HKCU |
| Beneficio | Fuerza modo exclusivo real en juegos; puede reducir latencia y tirones. |
| Efectos colaterales | Rompe superposición de algunos juegos y capturas. |
| Reversión | Restaura valores previos |
| Riesgo | Avanzado |
| Veredicto | **Make opt-in** — puede romper overlays y capturas de juegos; advertencia requerida. |

### gaming.global_timer_resolution — Resolución de temporizador global en juegos (22H2+)

| Campo | Valor |
|---|---|
| Cambio | `HKLM\...\kernel\GlobalTimerResolutionRequests = 1` |
| Valor por defecto | `0` o ausente |
| Min build | 22621 (22H2) |
| Builds/ediciones | Win11 22H2+; requiere reinicio |
| Beneficio | Solicitudes de temporizador de alta precisión se aplican consistente; reduce micro-tirones en algunos juegos. |
| Efectos colaterales | En portátiles puede aumentar ligeramente consumo en reposo. |
| Reversión | Restaura valor previo; requiere reinicio |
| Riesgo | Moderado |
| Veredicto | **Keep** |

### gaming.nvidia_telemetry — Desactivar telemetría de NVIDIA

| Campo | Valor |
|---|---|
| Cambio | Servicio `NvTelemetryContainer` (Start=4) + claves `EnableRID*` = 0 + `OptInOrOutPreference = 0` |
| Valor por defecto | Servicio automático; telemetría habilitada |
| Builds/ediciones | Solo si hay software NVIDIA instalado |
| Beneficio | Deshabilita telemetría de NVIDIA sin afectar app, ShadowPlay ni rendimiento diario. |
| Efectos colaterales | Ninguno crítico. |
| Reversión | Restaura tipo de servicio y claves |
| Riesgo | Seguro |
| Veredicto | **Keep** |

### gaming.nvidia_per_core_dpc — NVIDIA: distribución DPC por núcleo

| Campo | Valor |
|---|---|
| Cambio | `HKLM\...\GraphicsDrivers\RmGpsPsEnablePerCpuCoreDpc = 1` |
| Valor por defecto | `0` o ausente |
| Builds/ediciones | Solo si hay controlador NVIDIA (nvlddmkm); requiere reinicio |
| Beneficio | Reparte interrupciones DPC entre núcleos en lugar de concentrar en núcleo 0. |
| Efectos colaterales | Ninguno crítico conocido. |
| Reversión | Restaura valor previo; requiere reinicio |
| Riesgo | Moderado |
| Veredicto | **Keep** |

---

## 4. Red / Latencia

### net.mmcss_throttling_off — Desactivar limitación de red multimedia (MMCSS)

| Campo | Valor |
|---|---|
| Cambio | `HKLM\...\Multimedia\SystemProfile\NetworkThrottlingIndex = 0xFFFFFFFF`, `SystemResponsiveness = 10`, tareas Games (GPU Priority=8, Priority=6, Scheduling Category=High, SFIO Priority=High) |
| Valor por defecto | `10` (throttling habilitado), `20`, prioridades medias |
| Builds/ediciones | Win10 y Win11; HKLM |
| Beneficio | Reduce jitter de red y micro-tirones; prioridad alta para juegos en MMCSS. |
| Efectos colaterales | Ninguno crítico. |
| Reversión | Restaura valores previos |
| Riesgo | Seguro |
| Veredicto | **Keep** |

### net.tcp_low_latency — Pila TCP/IP de baja latencia (Nagle / ACK inmediato)

| Campo | Valor |
|---|---|
| Cambio | Vía `TcpLatencyService`: `TcpAckFrequency=1`, `TCPNoDelay=1`, `TcpDelAckTicks=0` en interfaces físicas activas |
| Valor por defecto | `TcpAckFrequency` variable, `TCPNoDelay=0`, `TcpDelAckTicks` variable |
| Builds/ediciones | Win10 y Win11; requiere admin |
| Beneficio | Reduce latencia de paquetes en juegos en línea. |
| Efectos colaterales | Puede aumentar ligeramente uso de CPU en redes muy activas. |
| Reversión | Restaura valores originales por interfaz |
| Riesgo | Moderado |
| Veredicto | **Keep** |

### net.nic_low_latency — Adaptador de red: desactivar ahorro de energía

| Campo | Valor |
|---|---|
| Cambio | Vía `NetworkAdapterTuningService`: desactiva EEE, PowerSaveMode/ULPMode, GigaLite, GreenEthernet en adaptadores Ethernet activos |
| Valor por defecto | Habilitado (varía por controlador) |
| Builds/ediciones | Win10 y Win11; solo Ethernet (no Wi-Fi) |
| Beneficio | Reduce microcortes de latencia y bajadas de enlace por ahorro de energía. |
| Efectos colaterales | Depende del controlador; Wi-Fi no se toca (intencional). |
| Reversión | Restaura valores originales por adaptador y propiedad |
| Riesgo | Avanzado |
| Veredicto | **Keep** |

### net.download_speed — Maximizar velocidad de descarga

| Campo | Valor |
|---|---|
| Cambio | Vía `NetworkSpeedService`: ventana de recepción TCP automática normal + búferes de recepción al máximo del controlador |
| Valor por defecto | Valores por defecto del controlador |
| Builds/ediciones | Win10 y Win11 |
| Beneficio | Reduce pérdidas de paquetes; ayuda en descargas sostenidas. |
| Efectos colaterales | No supera límite del plan de Internet; depende de router/servidor/controlador. |
| Reversión | Restaura valores originales por adaptador y plantilla TCP |
| Riesgo | Seguro |
| Veredicto | **Keep** |

### net.upload_speed — Maximizar velocidad de subida

| Campo | Valor |
|---|---|
| Cambio | Vía `NetworkSpeedService`: búferes de transmisión al máximo + `NonBestEffortLimit=0` (QoS) |
| Valor por defecto | Valores por defecto del controlador; QoS reservado |
| Builds/ediciones | Win10 y Win11 |
| Beneficio | Subidas y envíos sostienen más caudal. |
| Efectos colaterales | No supera tasa contratada; depende de infraestructura. |
| Reversión | Restaura valores originales por adaptador y directiva QoS |
| Riesgo | Seguro |
| Veredicto | **Keep** |

---

## 5. Apariencia / UX

### ui.show_extensions — Mostrar extensiones de archivo

| Campo | Valor |
|---|---|
| Cambio | `HKCU\...\Explorer\Advanced\HideFileExt = 0` |
| Valor por defecto | `1` (ocultas) |
| Builds/ediciones | Win10 y Win11; HKCU |
| Beneficio | Mejora claridad y seguridad (evita ejecutables disfrazados como PDF). |
| Efectos colaterales | Ninguno. |
| Reversión | Restaura `1` |
| Riesgo | Seguro |
| Veredicto | **Keep** |

### ui.show_hidden — Mostrar archivos ocultos

| Campo | Valor |
|---|---|
| Cambio | `HKCU\...\Explorer\Advanced\Hidden = 1` |
| Valor por defecto | `2` (no mostrar) |
| Builds/ediciones | Win10 y Win11; HKCU |
| Beneficio | Muestra archivos y carpetas ocultos. |
| Efectos colaterales | Ninguno. |
| Reversión | Restaura `2` |
| Riesgo | Seguro |
| Veredicto | **Keep** |

### ui.classic_context_menu — Menú contextual clásico (Win11)

| Campo | Valor |
|---|---|
| Cambio | `HKCU\...\CLSID\{86ca1aa0-...}\InprocServer32\(Default) = ""` |
| Valor por defecto | Valor con shell extendido |
| Min build | 22000 (Win11) |
| Builds/ediciones | Win11 |
| Beneficio | Restaura menú clásico de clic derecho. |
| Efectos colaterales | No aplica en Win10; puede requerir reinicio de Explorer. |
| Reversión | Restaura valor previo |
| Riesgo | Seguro |
| Veredicto | **Keep** |

### ui.end_task_taskbar — Habilitar 'Finalizar tarea' en barra de tareas (Win11)

| Campo | Valor |
|---|---|
| Cambio | `HKCU\...\Explorer\Advanced\TaskbarDeveloperSettings\TaskbarEndTask = 1` |
| Valor por defecto | `0` o ausente |
| Min build | 22621 (22H2) |
| Builds/ediciones | Win11 22H2+ |
| Beneficio | Añade "Finalizar tarea" al menú contextual de apps en barra de tareas. |
| Efectos colaterales | Ninguno. |
| Reversión | Restaura valor previo |
| Riesgo | Seguro |
| Veredicto | **Keep** |

### ui.disable_sticky_keys — Desactivar Sticky Keys

| Campo | Valor |
|---|---|
| Cambio | `HKCU\Control Panel\Accessibility\StickyKeys\Flags = "506"` |
| Valor por defecto | `"510"` |
| Builds/ediciones | Win10 y Win11; HKCU |
| Beneficio | Evita activación accidental de Sticky Keys al pulsar Shift repetidamente. |
| Efectos colaterales | Sticky Keys no se activa con Shift; usuario con necesidades de accesibilidad puede verse afectado. |
| Reversión | Restaura `"510"` |
| Riesgo | Seguro |
| Veredicto | **Make opt-in** — afecta funcionalidad de accesibilidad; advertencia para usuarios que dependen de Sticky Keys. |

---

## 6. Sistema / Mantenimiento

### system.services_trim — Poner servicios no esenciales en Manual o Deshabilitado

| Campo | Valor |
|---|---|
| Cambio | 21 servicios (DiagTrack, dmwappushservice, WMPNetworkSvc, Fax, RetailDemo, wisvc, MapsBroker, RemoteRegistry, AJRouter, PNRPsvc, p2psvc, p2pimsvc, PNRPAutoReg, PeerDistSvc, WinRM, diagsvc, WerSvc, WalletService, SEMgrSvc, SysMain, TrkWks) a Manual (3) o Deshabilitado (4) |
| Valor por defecto | Automático (2) para la mayoría |
| Builds/ediciones | Win10 y Win11; solo servicios presentes; PowerShell |
| Beneficio | Reduce telemetría, diagnóstico secundario, informes de errores, servicios IoT, red P2P, etc. |
| Efectos colaterales | Puede afectar Windows Insider, fax, mapas sin conexión, administración remota, diagnóstico de Microsoft. SysMain en Manual puede afectar carga de aplicaciones en HDD. |
| Reversión | Restaura tipo de inicio original de cada servicio; reiniciar si es necesario |
| Riesgo | Moderado |
| Veredicto | **Make opt-in** — deshabilitar servicios críticos (WerSvc, RemoteRegistry) puede afectar diagnóstico y administración; SysMain en Manual afecta HDD. Advertencia clara requerida. |

### system.fast_startup_off — Desactivar inicio rápido

| Campo | Valor |
|---|---|
| Cambio | `HKLM\...\Power\HiberbootEnabled = 0` |
| Valor por defecto | `1` |
| Builds/ediciones | Win10 y Win11; requiere reinicio |
| Beneficio | Apagado completo; evita problemas de controladores, doble arranque, estados inconsistentes. |
| Efectos colaterales | Arranque algo más lento. |
| Reversión | Restaura `1` |
| Riesgo | Moderado |
| Veredicto | **Keep** |

### system.telemetry_tasks — Deshabilitar tareas de telemetría y compatibilidad

| Campo | Valor |
|---|---|
| Cambio | Vía `ScheduledTaskService.Apply()`: deshabilita tareas programadas de telemetría, compatibilidad, feedback, errores |
| Valor por defecto | Tareas habilitadas |
| Builds/ediciones | Win10 y Win11 |
| Beneficio | Reduce CPU/disco en segundo plano de tareas de telemetría. |
| Efectos colaterales | Microsoft puede recrear algunas tareas tras actualización de Windows. |
| Reversión | `ScheduledTaskService.Restore()` restaura estado original |
| Riesgo | Seguro |
| Veredicto | **Keep** |

### system.maintenance_tasks — Deshabilitar tareas de mantenimiento secundarias

| Campo | Valor |
|---|---|
| Cambio | Vía `ScheduledTaskService.ApplyMaintenance()`: StartupAppTask, PcaPatchDbTask, WinSAT, actualizaciones de Mapas |
| Valor por defecto | Tareas habilitadas |
| Builds/ediciones | Win10 y Win11 |
| Beneficio | Reduce tareas en segundo plano; no toca Defender, Windows Update ni TRIM. |
| Efectos colaterales | Ninguno crítico. |
| Reversión | `ScheduledTaskService.RestoreMaintenance()` |
| Riesgo | Moderado |
| Veredicto | **Keep** |

### system.network_discovery_manual — Descubrimiento de red en Manual

| Campo | Valor |
|---|---|
| Cambio | fdPHost, FDResPub, SSDPSRV a Manual (3) |
| Valor por defecto | Automático (2) |
| Builds/ediciones | Win10 y Win11 |
| Beneficio | Reduce tráfico UPnP/SSDP en PCs gaming que no comparten impresoras ni carpetas. |
| Efectos colaterales | No funciona impresora en red ni Chromecast/DLNA desde Windows. |
| Reversión | Restaura tipo de inicio original |
| Riesgo | Moderado |
| Veredicto | **Make opt-in** — advadir que rompe impresión en red y DLNA/Chromecast. |

### system.driver_updates_manual — Instalar controladores solo a mano

| Campo | Valor |
|---|---|
| Cambio | `HKLM\...\DriverSearching\SearchOrderConfig = 0` |
| Valor por defecto | `3` o ausente |
| Builds/ediciones | Win10 y Win11; HKLM |
| Beneficio | Evita que Windows Update sustituya controladores de GPU, audio, red. |
| Efectos colaterales | Los controladores no se actualizan automáticamente; usuario debe instalarlos manualmente. |
| Reversión | Restaura valor previo |
| Riesgo | Moderado |
| Veredicto | **Make opt-in** — Windows Update no actualiza controladores; usuario responsable de mantenerlos. |

---

## 7. Debloat (Remoción de AppX y componentes)

### Nota general sobre Debloat

Todos los tweaks de debloat usan `Remove-AppxPackage -AllUsers` (usuario actual) y `Remove-AppxProvisionedPackage -Online` (perfiles nuevos). **No son reversibles automáticamente** (`Reversible = false`). El usuario debe reinstalar desde Microsoft Store si lo necesita. Las notas en cada entrada advierten de esto.

### debloat.widgets — Eliminar Widgets y Panel de noticias (Win11)

| Campo | Valor |
|---|---|
| Cambio | Desinstala `MicrosoftWindows.Client.WebExperience` y `Microsoft.WidgetsPlatformRuntime` (todos los usuarios + provisionados) + directivas `AllowNewsAndInterests=0`, `DisableWidgetsBoard=1`, `TaskbarDa=0` |
| Reversible | **No** (`Reversible = false`) |
| Min build | 22000 (Win11) |
| Beneficio | Elimina Widgets y panel de noticias; no es solo ocultación del botón. |
| Efectos colaterales | Puede afectar superficies web del shell que compartan el paquete. Windows Update/Store podrían reinstalar componentes. |
| Reversión | **No automática.** Reinstalar desde Microsoft Store o PowerShell. |
| Riesgo | Moderado |
| Veredicto | **Make opt-in** — eliminación irreversible; advertir que Windows Update puede reinstalar. |

### debloat.xbox_ecosystem — Desinstalar aplicaciones Xbox y Gaming Services

| Campo | Valor |
|---|---|
| Cambio | Desinstala 8 paquetes Xbox + detiene y borra claves de servicio `GamingServices`, `GamingServicesNet` |
| Reversible | **No** |
| Builds/ediciones | Win10 y Win11 |
| Beneficio | Elimina Xbox App, Game Bar, Identity Provider, componentes AppX. |
| Efectos colaterales | **Afecta Game Pass, instalaciones de juegos de Microsoft Store, Game Bar, Xbox Live.** Windows/Store podrían reinstalar. |
| Reversión | **No automática.** Reinstalar desde Microsoft Store. |
| Riesgo | Moderado |
| Veredicto | **Make opt-in** — advertencia crítica sobre Game Pass y juegos de Microsoft Store. |

### debloat.xbox_live_services — Desactivar servicios Xbox Live y accesorios

| Campo | Valor |
|---|---|
| Cambio | `XblAuthManager`, `XblGameSave`, `XboxNetApiSvc`, `XboxGipSvc` a Deshabilitado (4) |
| Reversible | Sí |
| Builds/ediciones | Win10 y Win11; solo si los servicios existen |
| Beneficio | Detiene servicios Xbox Live en segundo plano. |
| Efectos colaterales | Puede afectar partidas sincronizadas, funciones online y accesorios Xbox. |
| Reversión | Restaura tipo de inicio original; iniciar servicios manualmente |
| Riesgo | Moderado |
| Veredicto | **Make opt-in** — advertir sobre funciones online de Xbox y Game Pass. |

### debloat.onedrive — Desinstalar OneDrive y quitar inicio automático

| Campo | Valor |
|---|---|
| Cambio | Desinstala cliente OneDrive (vía OneDriveSetup.exe o winget), detiene procesos, quita tarea de actualización, inicio automático, acceso de Explorador, bloquea sincronización (`DisableFileSyncNGSC=1`) |
| Reversible | **No** |
| Builds/ediciones | Win10 y Win11 |
| Beneficio | Elimina cliente OneDrive y sus procesos en segundo plano. |
| Efectos colaterales | **No borra archivos en OneDrive.com.** Los datos siguen disponibles en la nube. Cloud Files de Windows se conserva. |
| Reversión | **No automática.** Reinstalar desde Microsoft Store. |
| Riesgo | Moderado |
| Veredicto | **Make opt-in** — advertir que no borra archivos sincronizados pero desinstala el cliente. |

### RemoveAppxTweak (35 entradas individuales)

Cada una desinstala un paquete AppX específico. Todas comparten el mismo patrón:

| Campo | Valor |
|---|---|
| Cambio | `Remove-AppxPackage -Name <package> -AllUsers` + `Remove-AppxProvisionedPackage -Online -PackageName <package>` |
| Reversible | **No** (`Reversible = false`) |
| Builds/ediciones | Win10 y Win11 (algunas con MinBuild) |
| Beneficio | Libera espacio y elimina apps no deseadas. |
| Efectos colaterales | La app deja de estar disponible; reinstalable desde Microsoft Store. Algunas (Correo/Calendario, Paint, Obtener ayuda, Teams) tienen riesgo Moderado por uso potencial. |
| Reversión | **No automática.** Reinstalar desde Microsoft Store. |
| Riesgo | Seguro / Moderado (ver lista abajo) |
| Veredicto | **Keep** con advertencias específicas |

**Entradas con RiskLevel.Moderado:**
- `debloat.get_help` — Obtener ayuda (soporte de Microsoft)
- `debloat.paint` — Paint (editor básico)
- `debloat.mail_calendar` — Correo y Calendario (requiere exportar cuentas antes)
- `debloat.teams_new` — Teams nuevo (no eliminar si se usa para trabajo/estudios)

**Entradas con MinBuild:**
- `debloat.devhome` — Dev Home (Win11 23H2+, build 22631+)
- `debloat.copilot_consumer` — App Copilot consumidor (Win11 22H2+, build 22621+)

**Lista completa de paquetes desinstalables:**
Clipchamp, Bing News, Bing Weather, Solitaire, Feedback Hub, Get Started/Tips, To Do, Power Automate, Dev Home, Copilot (consumer), 3D Viewer, 3D Builder, Mixed Reality Portal, People, Skype (AppX), Maps, Office Hub, Your Phone, Quick Assist, Camera, Sticky Notes, Sound Recorder, Media Player, Movies & TV, Get Help, Outlook (new), Whiteboard, Journal, Alarms & Clock, Paint, Cortana (legacy), Mobile Plans, Print 3D, Wallet, Network Speed Test, Mail & Calendar, Teams (new), Teams (consumer), Microsoft Family.

### debloat.edge_policies — Limpiar barra lateral y compras de Microsoft Edge

| Campo | Valor |
|---|---|
| Cambio | `HKLM\...\Edge\HubsSidebarEnabled = 0`, `EdgeShoppingAssistantEnabled = 0`, `NewTabPageContentEnabled = 0` |
| Valor por defecto | `1` o ausente |
| Builds/ediciones | Win10 y Win11; requiere Edge instalado |
| Beneficio | Desactiva barra lateral, asistente de compras/cupones, contenido patrocinado de nueva pestaña. |
| Efectos colaterales | Ninguno crítico. |
| Reversión | Restaura valores previos |
| Riesgo | Moderado |
| Veredicto | **Keep** |

---

## Resumen de Veredictos

| Categoría | Keep | Make opt-in | Remove |
|---|---|---|---|
| Privacidad | 16 | 0 | 0 |
| Rendimiento | 6 | 4 | 0 |
| Gaming | 8 | 3 | 0 |
| Red/Latencia | 5 | 0 | 0 |
| Apariencia/UX | 5 | 1 | 0 |
| Sistema/Mantenimiento | 4 | 3 | 0 |
| Debloat | 0 | 7+ | 0 |
| **Total** | **44** | **18** | **0** |

## Recomendaciones de UI

1. **Tweaks con `Reversible = false`** (debloat AppX, widgets, Xbox ecosystem, OneDrive): mostrar advertencia prominente antes de aplicar: "Esta acción no se puede deshacer desde la aplicación. Reinstala desde Microsoft Store si lo necesitas."
2. **Tweaks que afectan accesibilidad** (Sticky Keys): advertir antes de aplicar.
3. **Tweaks que afectan servicios críticos** (Services Trim, WerSvc, RemoteRegistry): advertir sobre impacto en diagnóstico y administración remota.
4. **Tweaks específicos de portátil** (Fast Startup, Hibernation, Memory Compression): advertir sobre impacto en batería.
5. **Tweaks de Xbox**: advertir específicamente sobre Game Pass y juegos de Microsoft Store.
6. **Mostrar estado real del sistema**: el `Detect` de cada tweak debe usarse para mostrar si el ajuste está aplicado actualmente, no solo lo que la app escribió por última vez.
7. **Builds mínimos**: respetar `MinBuild` y `Target` (Windows10And11 / Windows11Only) para no mostrar opciones no aplicables.

## Riesgos pendientes de revisión con el propietario

- **Services Trim**: `WerSvc` (informes de errores) y `RemoteRegistry` deshabilitados pueden afectar soporte empresarial y diagnóstico. Considerar excluirlos de la lista predeterminada.
- **SysMain a Manual**: en equipos con HDD (no SSD) puede degradar significativamente la carga de aplicaciones.
- **Debloat de Xbox**: `Microsoft.GamingServices` es necesario para Game Pass y algunos juegos de Microsoft Store. Eliminarlo rompe esas funciones sin forma sencilla de restaurar desde la app.
- **Debloat de OneDrive**: no elimina archivos en la nube, pero desinstala el cliente; usuarios que dependen de sincronización automática se verán afectados.
- **NVIDIA Per-Core DPC**: solo válido para GPUs NVIDIA; en otros sistemas la clave no existe y `Detect` devuelve `null`.

---

*Estado: borrador para revisión del propietario. Ningún cambio de comportamiento se ha implementado aún basándose en este documento.*