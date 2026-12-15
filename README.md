# Skilly Windows

Asistente de voz para Windows 10/11, escrito en C# con .NET 8 y WPF, inspirado en [Skilly](https://github.com/tryskilly/skilly) y [Clicky](https://github.com/farzaa/clicky). Comparte pantalla con Gemini Live y puede señalar, mover el ratón o hacer un clic izquierdo según tu petición.

**Versión preliminar:** compila para Windows x64 y pasa 68 comprobaciones de lógica. Todavía no se ha ejecutado en Windows ni probado una conversación real con Gemini. La captura GPU, audio, DPI y clics requieren validación en un equipo Windows.

## Descargar y abrir, sin Terminal

[Descargar SkillyWindows para Windows x64](https://github.com/polaca1/skilly-windows/raw/refs/heads/main/downloads/SkillyWindows-v4-Windows-x64.zip)

1. Extrae el ZIP y abre `SkillyWindows.exe`. Incluye .NET; no hace falta instalarlo. El ejecutable no tiene firma digital.
2. En **Ajustes**, añade tus claves de Gemini API. La selección y rotación son automáticas.
3. Elige un monitor y pulsa **Compartir pantalla**.
4. Pulsa **Iniciar conversación** o **Ctrl+Alt+Espacio** y habla. Usa auriculares.
5. **Ctrl+Alt+Esc** detiene la sesión y el control. Para cerrar la aplicación, usa **Salir** en la bandeja del sistema.

Requiere Windows 10 versión 2004 o posterior, o Windows 11, en x64.

## Registrar y revisar conversaciones

La versión 0.4 muestra **Nuestra conversación** con las transcripciones automáticas de tu voz y de la IA. La prioridad es poder revisar ejemplos reales de respuestas equivocadas antes de ajustar sus instrucciones.

1. Habla con la app y reproduce el problema.
2. Si responde mal, pulsa **Marcar aquí una respuesta incorrecta** para dejar un punto de referencia.
3. Pulsa **Exportar conversación y diagnóstico** y guarda un JSON o TXT. El archivo incluye también funciones solicitadas, resultados, errores, modelo, instrucciones activas, cambios de clave y estado de captura.
4. Revisa el archivo y adjúntalo al chat donde estás desarrollando la app para que se puedan analizar los fallos concretos.

Los registros se guardan automáticamente en `%LOCALAPPDATA%\SkillyWindows\Logs`. La ventana muestra las últimas 500 entradas de la vista elegida; la exportación conserva todo el registro de esa ejecución. No se envían automáticamente, ni incluyen audio o imágenes. Las claves API configuradas se ocultan, pero la conversación y el texto escrito pueden contener datos personales. **Abrir carpeta de registros** permite recuperar una conversación anterior.

Para escribir, pide por ejemplo «haz clic en el cuadro de búsqueda y escribe hola». La función `type_text` inserta hasta 4000 unidades UTF-16 por llamada y admite acentos y emojis. Se detiene si cambia la ventana activa, se pulsa una tecla modificadora, cambia a Solo señalar o se para la sesión. La app informa de una escritura parcial para que la IA no repita el texto completo.

La captura ahora usa un único trabajador, recrea sus buffers al cambiar la resolución y vigila bloqueos para intentar recuperarse. El estado distingue una pausa por silencio de una captura activa. **Reiniciar captura** permite recuperarla manualmente. Estos cambios requieren prueba en Windows; los registros mostrarán si persiste el problema.

## Cómo actúa

Empieza en **Automático**: Gemini elige entre señalar, mover el ratón o hacer clic para cumplir tu petición. Puedes elegir cómo actúa por voz o mediante el desplegable.

| Petición | Comportamiento previsto |
| --- | --- |
| «Explícame este botón» | Señalar con el puntero de color |
| «Abre esa pestaña» | Mover el ratón y hacer clic |
| «Solo señala, no hagas clic» | Restringir el control al puntero visual |
| «Usa el puntero de color para hacer clic» | Clic en el objetivo y devolver el ratón a su posición |
| «Vuelve a automático» | Permitir que Gemini elija de nuevo la función |

La interpretación de la voz depende de Gemini. La aplicación valida los permisos del modo activo y las coordenadas antes de ejecutar acciones. Los objetivos se limitan al monitor compartido y requieren una imagen enviada en los últimos 15 segundos. Incluye escritura Unicode en el campo que tenga el foco, sin pulsar Enter. No incluye arrastre, clic derecho ni doble clic.

## Captura, privacidad y claves

- Windows.Graphics.Capture, JPEG de máximo 1280 píxeles de ancho y 1 imagen por segundo mientras se detecta voz, con 700 ms de margen.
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

Las pruebas comprueban permisos de modos, coordenadas, rotación y agotamiento de claves, clasificación de errores, registros y transcripciones, recuperación de captura y disposición de las estructuras Win64 del ratón. No sustituyen las pruebas de integración en Windows con Gemini.

## Referencias y dependencias

Implementación nueva C#/WPF inspirada en el funcionamiento documentado de [Skilly](https://github.com/tryskilly/skilly), derivado de [Clicky](https://github.com/farzaa/clicky). No es un proyecto oficial de sus autores.

Utiliza [NAudio 2.2.1](https://github.com/naudio/NAudio) (MIT), .NET y Windows SDK. Consulta [la documentación oficial de Gemini Live](https://ai.google.dev/gemini-api/docs/live).
