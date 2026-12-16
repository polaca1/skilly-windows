# Skilly Windows

Asistente de voz para Windows 10/11, escrito en C# con .NET 8 y WPF, inspirado en [Skilly](https://github.com/tryskilly/skilly) y [Clicky](https://github.com/farzaa/clicky). Comparte pantalla con Gemini Live y puede señalar, mover el ratón o hacer un clic izquierdo según tu petición.

**Versión preliminar:** compila para Windows x64 y pasa 141 comprobaciones de lógica. Esta versión 0.6.1 todavía no se ha ejecutado en Windows ni probado con una conversación real de Gemini. La captura GPU, audio, DPI y clics requieren validación en un equipo Windows.

## Descargar y abrir, sin Terminal

[Descargar SkillyWindows para Windows x64](https://github.com/polaca1/skilly-windows/raw/refs/heads/main/downloads/SkillyWindows-v6.1-Windows-x64.zip)

1. Extrae el ZIP y abre `SkillyWindows.exe`. Incluye .NET; no hace falta instalarlo. El ejecutable no tiene firma digital.
2. En **Administrar claves y ajustes**, añade tus claves de Gemini API. En el selector **Clave de Gemini**, elige una principal o **Automática**; si falla, intentará otra.
3. Elige un monitor e inicia la sesión. La pantalla se comparte continuamente a 1 fps, también en silencio. Si eliges otro monitor durante la sesión, cambia automáticamente. Al parar la sesión se detiene la captura.
4. Pulsa **Iniciar conversación** o **Ctrl+Alt+Espacio** y habla. Usa auriculares.
5. **Ctrl+Alt+Esc** detiene la sesión y el control. Usa **Parar todo** para detener voz, captura y acciones conservando la ventana y el registro. **Cerrar Skilly por completo** y la X cierran la aplicación y su bandeja. **Ocultar en bandeja** es la opción para mantenerla abierta.

Requiere Windows 10 versión 2004 o posterior, o Windows 11, en x64.

## Corrección de arranque en 0.6.1

El proceso auxiliar de 0.6 utilizaba `Console.InputEncoding`/`OutputEncoding` y entrada/salida de consola desde el ejecutable WPF. Cambiar la página de códigos de una consola inexistente puede fallar en Windows; además, el cliente descartaba stderr y mezclaba el fin del canal con una respuesta demasiado grande. Eso ocultaba los fallos anteriores a cualquier decisión del cerebro.

- La comunicación ahora usa un **canal local con nombre**, UTF-8 explícito y ninguna dependencia de consola. El auxiliar debe identificar su PID, versión y protocolo antes de recibir órdenes.
- Antes de conectar la voz se comprueba que el auxiliar pueda leer las ventanas. **Comprobar control de Windows**, en la tarjeta del cerebro, hace la misma prueba sin usar claves ni consumir cuota.
- Los cierres inesperados conservan código de salida, stderr y archivo de fallo de arranque en el registro local. Un EOF y una respuesta demasiado grande tienen mensajes distintos.
- Una función reenviada con otro identificador en el mismo turno no repite la acción. Los resultados reutilizados se marcan como anteriores, y los fallos se devuelven con `retryable=false`.
- Si un comando que podía cambiar Windows pierde la respuesta, se marca **incierto**, sin repetirlo automáticamente.

Las pruebas incluyen procesos hijos y canales reales, Unicode, fallo antes de conectar, versión incompatible, cierre inesperado, límite de espera y cancelación. Se ejecutaron en Linux; todavía hace falta probar esta versión del host gráfico y UI Automation en Windows. Compilar no demuestra que todos los proveedores de accesibilidad funcionen.

### Prueba de la corrección

1. Cierra la versión anterior desde la bandeja y abre el nuevo `.exe`. Debe decir **Skilly 0.6.1**.
2. Pulsa **Comprobar control de Windows**. Debe mostrar «Controlador de Windows listo» y el número de ventanas detectadas.
3. Inicia una sesión y pide «Abre Chrome».
4. Si el primer paso falla, exporta el registro: ahora incluirá el diagnóstico del auxiliar. Cambiar de modelo o de clave no corrige un fallo de este canal.

## Arquitectura nueva en 0.6

La voz de Gemini Live delega las tareas a un controlador independiente. Ya no decide directamente las coordenadas de cada clic.

1. **Identidad nativa de aplicaciones.** Para órdenes como «ve a Chrome», busca el proceso `chrome.exe`, activa su ventana y comprueba el proceso en primer plano. Una ventana de Steam titulada «Google Chrome» no pasa la verificación. Si Chrome está ausente no se abre otra aplicación como sustituto. Estas órdenes sencillas no consumen una petición al modelo de razonamiento.
2. **UI Automation.** Las tareas complejas reciben ventanas, controles, nombres, estados, valores no protegidos e identificadores de la observación actual. Se prefiere activar ventanas, invocar controles, editar campos y desplazar contenedores mediante sus patrones de accesibilidad. Los identificadores caducados y los campos de contraseña se bloquean.
3. **Cerebro separado.** El selector permite elegir `gemini-4-hydrogen` (predeterminado), `gemini-4-carbon` o `gemini-4-neon`; también se puede escribir otro modelo compatible en ajustes. La voz conserva el modelo Live. Se usan tus claves de Gemini, con estados y rotación separados para voz y cerebro.
4. **Comprobación de resultados.** El controlador comprueba el proceso activo, los cambios de valor y el desplazamiento cuando el proveedor los expone. Un clic enviado no demuestra que la tarea esté completa. Los resultados sin prueba se devuelven como no verificados; un resultado incierto no se repite automáticamente.
5. **Interrupción y cierre.** El lector de voz sigue recibiendo transcripciones y cancelaciones mientras se ejecuta una tarea. Las funciones duplicadas tienen un único resultado. La accesibilidad se ejecuta en un proceso auxiliar que se cancela al parar/cerrar o si se bloquea, sin cerrar aplicaciones que el usuario haya abierto.

La tarea usa hasta siete decisiones y un límite de tiempo de 100 segundos. Las capturas siguen a 1 fps durante la sesión y sirven de apoyo al cerebro. El clic por coordenadas se limita a la ventana/aplicación correctas y exige una captura actual. Algunas interfaces dibujadas a medida no exponen controles útiles; el sistema puede pedir ayuda o dejar el resultado sin verificar.

### Modelos y nivel gratuito

Según la [tarifa oficial consultada](https://ai.google.dev/gemini-api/docs/pricing#gemini-4-hydrogen), Hydrogen dispone de nivel gratuito con límites. Depende de la región, el proyecto, su nivel de facturación y la cuota disponible: una clave creada gratis no garantiza uso gratuito en un proyecto de pago. Carbon y Neon requieren facturación. No hay cambio automático a un modelo de pago cuando Hydrogen agota cuota. Cada decisión compleja añade una llamada de razonamiento, además de la sesión Live.

No se ha medido una mejora comparativa de los modelos en esta aplicación ni se ha probado esta versión en Windows con claves reales. Las 141 comprobaciones incluyen decisiones/HTTP simulados y procesos reales para el canal; no sustituyen la prueba real de UI Automation, voz y visión en Windows.

### Primera prueba recomendada

1. Cierra la versión anterior desde la bandeja y abre el ejecutable nuevo (0.6.1).
2. Añade/selecciona tus claves, deja Hydrogen como cerebro y elige monitor.
3. Inicia la sesión con Chrome y Steam abiertos y di «ve a Chrome». El registro **Resultado** debe indicar que Windows confirmó `chrome.exe` en primer plano. Si Windows no permite el cambio, se informa del fallo.
4. Prueba «en Chrome pulsa [etiqueta visible]» y una escritura en un campo normal. No uses campos de contraseña para la prueba.
5. Pulsa **Parar todo** durante una tarea: el auxiliar y las acciones pendientes deben detenerse. **Cerrar Skilly por completo** cierra también la bandeja. Puedes exportar el registro si algo no coincide.

## Registrar y revisar conversaciones

La ventana muestra **Conversación** con las transcripciones automáticas de tu voz y de la IA. La prioridad es poder revisar ejemplos reales de respuestas equivocadas antes de ajustar sus instrucciones.

1. Habla con la app y reproduce el problema.
2. Si responde mal, pulsa **Marcar respuesta incorrecta** para dejar un punto de referencia.
3. Pulsa **Exportar conversación** y guarda un JSON o TXT. El archivo incluye decisiones del cerebro, observaciones de accesibilidad, proceso activo, resultados comprobados, errores, modelos, instrucciones, cambios de clave y estado de captura.
4. Revisa el archivo y adjúntalo al chat donde estás desarrollando la app para que se puedan analizar los fallos concretos.

Los registros se guardan automáticamente en `%LOCALAPPDATA%\SkillyWindows\Logs`. La ventana muestra las últimas 500 entradas de la vista elegida; la exportación conserva todo el registro de esa ejecución. No se envían automáticamente, ni incluyen audio o imágenes. Las claves API configuradas se ocultan, pero la conversación y el texto escrito pueden contener datos personales. **Abrir carpeta de registros** permite recuperar una conversación anterior.

Para escribir, pide por ejemplo «en Chrome escribe hola en el cuadro de búsqueda». El cerebro localiza un campo editable y utiliza `ValuePattern` cuando está disponible, comprobando el valor resultante. En controles Edit compatibles puede insertar Unicode con el foco comprobado. No se pulsa Enter ni se escribe en campos de contraseña; una sustitución que no pueda hacerse de forma fiable se rechaza. Los límites son 4000 unidades UTF-16 por llamada.

La captura usa un único trabajador, recrea sus buffers al cambiar la resolución y vigila bloqueos para intentar recuperarse. Solo está activa durante una sesión, sin depender de si estás hablando. **Recuperar captura** permite recuperarla manualmente. Estos cambios requieren prueba en Windows; los registros mostrarán si persiste el problema.

## Cómo actúa

Empieza en **Automático**: Gemini elige entre señalar, mover el ratón, hacer clic, escribir o desplazar contenido para cumplir tu petición. Puedes elegir cómo actúa por voz o mediante el desplegable.

| Petición | Comportamiento previsto |
| --- | --- |
| «Explícame este botón» | Señalar con el puntero de color |
| «Abre esa pestaña» | Mover el ratón y hacer clic |
| «Solo señala, no hagas clic» | Restringir el control al puntero visual |
| «Usa el puntero de color para hacer clic» | Clic en el objetivo y devolver el ratón a su posición |
| «Haz scroll hacia abajo en el chat» | Desplazar contenido con la rueda sobre el área indicada |
| «Vuelve a automático» | Permitir que Gemini elija de nuevo la función |

La interpretación de la voz depende de Gemini. La aplicación valida los permisos del modo activo y las coordenadas antes de ejecutar acciones. Los objetivos se limitan al monitor compartido y requieren una imagen enviada en los últimos 15 segundos. Incluye escritura en campos editables identificados, sin pulsar Enter. No incluye arrastre, clic derecho, doble clic ni ejecución arbitraria de comandos. Oculta Skilly en la bandeja para que su ventana no tape la aplicación destino.

## Captura, privacidad y claves

- Windows.Graphics.Capture, JPEG de máximo 1280 píxeles de ancho y hasta 1 imagen por segundo continuamente durante la sesión, también en silencio. No hay un modo de compartir independiente de la sesión. Detenerla libera la captura y cancela el envío.
- Audio de entrada PCM a 16 kHz y de salida a 24 kHz mediante Gemini Live por WebSocket.
- No se guardan grabaciones ni capturas en disco; sí se guarda el registro de texto y diagnóstico. La conversación envía audio e imágenes a Google.
- Las claves se guardan en texto en `%LOCALAPPDATA%\SkillyWindows\settings.json`. Ese archivo no forma parte del repositorio ni del ejecutable; no lo compartas.
- Si una clave falla, se intenta la siguiente y se muestra su estado. Cambiar de clave requiere reconectar: puede haber una pausa y se pierde el contexto anterior. La cuota suele compartirse entre claves del mismo proyecto.
- El modelo Live es editable en Ajustes; su disponibilidad depende de Google, del proyecto y de la región.

Consulta [LEEME.txt](LEEME.txt) para los detalles de uso y limitaciones.

## Compilar

En Visual Studio 2022 con la carga de trabajo **Desarrollo de escritorio de .NET** y el SDK de .NET 8, abre `SkillyWindows/SkillyWindows.csproj`. Para publicar, usa **Publicar → Carpeta**, destino `win-x64`, implementación independiente y un único archivo.

También se puede compilar desde un SDK .NET 8:

```sh
dotnet run --project PolicyChecks/PolicyChecks.csproj -c Release
dotnet publish SkillyWindows/SkillyWindows.csproj -c Release -o dist
```

Las pruebas comprueban los permisos, registros, paquetes de entrada, selección/rotación de claves, HTTP de razonamiento y casos simulados de agente: Chrome frente a Steam con títulos engañosos, controles caducados/protegidos, modo Guide, cancelación, llamadas duplicadas, resultados inciertos y evidencias de finalización. No sustituyen las pruebas de integración en Windows con Gemini.

## Referencias y dependencias

Implementación nueva C#/WPF inspirada en el funcionamiento documentado de [Skilly](https://github.com/tryskilly/skilly), derivado de [Clicky](https://github.com/farzaa/clicky). No es un proyecto oficial de sus autores.

Utiliza [NAudio 2.2.1](https://github.com/naudio/NAudio) (MIT), .NET y Windows SDK. Consulta [la documentación oficial de Gemini Live](https://ai.google.dev/gemini-api/docs/live).
