# Órbita

**Prototipo en desarrollo para Windows x64** · [Proponer una mejora](https://github.com/EnzoLimo/Orbita/issues/new) · [Informar de un problema de seguridad](https://github.com/EnzoLimo/Orbita/security/advisories/new)

Órbita es un asistente de escritorio que combina conversación, voz y automatización. Puedes escribir una orden o decir «Órbita, abre Brave y busca Steam», crear recordatorios y trabajar con una cápsula flotante.

Todavía queda mucho por mejorar. El reconocimiento puede confundir nombres, una aplicación puede cambiar sus controles y los tiempos de respuesta dependen del equipo y del proveedor. Empieza con tareas reversibles, revisa el destino de cada orden y supervisa la ejecución.

## Antes de instalar

**Windows x64 · Unidad D con 4 GB libres · Internet durante la instalación · Uso personal experimental no comercial**

- **Voz local.** El instalador incluye Parakeet y descarga Piper y nueve voces en seis idiomas. Puedes elegir Daniela (español de Argentina). La síntesis y la transcripción funcionan en el equipo. Activa la escucha solo cuando quieras usarla.
- **Tu propio ChatGPT.** Puedes omitir la conexión o elegir **ChatGPT → Iniciar sesión** y autorizar tu cuenta en el navegador. No se incluye una cuenta, suscripción ni acceso garantizado a modelos. Se aplican los límites de tu cuenta y la [licencia no comercial del componente de inicio de sesión](chat/LICENSE).
- **Qué sale del equipo.** Cuando usas un modelo en línea, la consulta transcrita se envía al proveedor elegido. Evita información sensible. En equipos compartidos, usa perfiles de Windows separados y cierra tus sesiones.
- **Descargas.** El instalador pesa unos 853 MB y descarga otros 769 MB desde Node.js, PyPI y Hugging Face. Comprueba las huellas SHA-256 de esos componentes. El instalador no lleva firma digital. Si Windows lo bloquea, no desactives las protecciones.

### [Descargar Instalar-Orbita.exe para Windows x64](https://github.com/EnzoLimo/Orbita/releases/download/v1.3.1-prototipo.1/Instalar-Orbita.exe)

1. Comprueba el archivo con `Get-FileHash .\Instalar-Orbita.exe -Algorithm SHA256` en PowerShell y compara el resultado con [SHA256SUMS.txt](https://github.com/EnzoLimo/Orbita/releases/download/v1.3.1-prototipo.1/SHA256SUMS.txt). Si no coincide, no lo ejecutes.
2. Ejecuta el instalador y espera a que termine. Se instala en `D:\Orbita\Aplicacion`. Si ya usas Órbita, ciérrala antes. La instalación puede reemplazar los archivos de la aplicación y reutilizar datos locales de tu usuario de Windows.
3. Elige la voz, abre Órbita y configura tus conexiones. Prueba primero una pregunta sencilla antes de permitir acciones en otras aplicaciones.

## Probar Gemini web

1. Abre Gemini en Chrome o Edge e inicia sesión con tu propia cuenta de Google.
2. Abre un chat nuevo y déjalo visible en su ventana.
3. En Órbita, entra en **Modelos → Gemini web → Vincular** y elige Gemini web como modelo.
4. Al terminar, pulsa **Desvincular**. En un equipo compartido, cierra también la sesión del navegador.

Esta integración experimental usa los controles de accesibilidad de la pestaña para enviar texto y leer respuestas. No requiere una clave de API ni aprobación del autor de Órbita. Se aplican la disponibilidad, los permisos y los límites de tu cuenta de Google. Si cambias de pestaña o de cuenta, vuelve a comprobar qué sesión estás vinculando.

## Privacidad y cuentas

- El repositorio contiene fuentes y avisos de terceros. No incluye sesiones, claves ni perfiles del autor.
- La detección de voz y la transcripción se procesan localmente con los componentes de voz instalados. El texto de las consultas puede enviarse al proveedor elegido. Algunas API generan cargos.
- Usa cuentas de Windows separadas para personas distintas. Quien use tu sesión desbloqueada podría utilizar las cuentas que dejaste abiertas. Desactiva la escucha cuando no la necesites.

## Compilar la aplicación

Necesitas Windows x64, el SDK de .NET 10 y el SDK de Windows. Desde la raíz del repositorio ejecuta en PowerShell lo siguiente.

```powershell
dotnet restore src/Orbita.csproj --locked-mode
dotnet build src/Orbita.csproj -c Release --no-restore
```

Estos comandos compilan la aplicación WPF. El instalador está configurado para D:\Orbita. Los modelos de voz, los entornos Python y Node.js y el SDK de inicio de sesión de ChatGPT se obtienen por separado. El ZIP de código fuente no incluye esos recursos. Para usar la aplicación, descarga el instalador de arriba.

## Ideas, recomendaciones y errores

¿Qué tarea te gustaría hacer con Órbita? [Abre un Issue en GitHub](https://github.com/EnzoLimo/Orbita/issues/new) o escribe a [gimoncitos@gmail.com](mailto:gimoncitos@gmail.com). Si algo falló, incluye tu versión de Windows, la orden de ejemplo, qué esperabas y qué ocurrió. Sustituye cualquier dato personal por ejemplos ficticios.

Los Issues son públicos. Para problemas de acceso a cuentas o exposición de información, sigue la [política de seguridad](SECURITY.md).

## Licencias

Consulta los [avisos y condiciones de distribución](NOTICE.txt). El código propio conserva sus derechos y no se concede una licencia general de redistribución. Los componentes de terceros tienen condiciones independientes.
