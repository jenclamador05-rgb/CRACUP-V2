# CRACUP V2 – Sistema de gestión para la Caja Rural de Ahorro y Crédito Unión de Productores

Proyecto de vinculación de **IF314 – Desarrollo de Software** (UNICAH). Sistema para **CRACUP**, caja rural de San Matías, El Paraíso, Honduras, que vende comida los sábados y domingos y presta dinero a sus socios y a particulares.

El sistema ordena tres áreas de la organización:

| Módulo | Qué resuelve |
| --- | --- |
| **Recaudación** | Jornadas de venta, tickets de cada venta, gastos y cierre con la ganancia del día |
| **Crédito** | Solicitud, aprobación por el comité, entrega del dinero, pagos (mora, interés y capital) y estado de cuenta |
| **Control** | Socios y clientes, aportaciones y ahorros, libro de caja, reportes, panel de control, usuarios y bitácora |

## Tecnología

- Aplicación de escritorio para **Windows**, en **C#** (.NET 10).
- Base de datos **SQL Server**.
- Pantallas en **HTML, CSS y JavaScript**, mostradas en una ventana con **WebView2**.
- El programa levanta un servidor local interno (solo en `127.0.0.1`) y no necesita internet.

## Requisitos

- Windows 10 u 11.
- **SQL Server** (Express o superior) y, para revisar la base, SQL Server Management Studio.
- **.NET 10 SDK** para compilar (en Visual Studio: carga de trabajo "Desarrollo de escritorio con .NET").
- **WebView2 Runtime** (viene instalado en Windows 11 y en la mayoría de equipos con Edge actualizado).

## Instalación y ejecución desde Visual Studio

1. **Crear la base de datos.** Abrir `01_CrearBaseDeDatos_V2.sql` en SQL Server Management Studio y ejecutarlo completo. Crea la base `CajaRuralV2DB` con sus tablas, vistas y datos iniciales (roles, parámetros y productos). Si la base ya existe, el script la recrea y borra sus datos.
2. **Abrir el proyecto.** En Visual Studio: *Archivo > Abrir > Proyecto o solución* y elegir `CajaRuralV2.csproj`.
3. **Ejecutar.** Presionar **F5**. Se abre la ventana del sistema.
4. **Primer ingreso.** Si la base está vacía, el programa crea al arrancar un usuario por cada rol. Las claves iniciales están definidas en `Servicios/AutenticacionServicio.cs`, método `CrearUsuarioInicial`. **Cambiarlas en la pantalla Usuarios** al entregar el sistema.

### Conexión a SQL Server

Por defecto el programa usa:

```
Server=.;Database=CajaRuralV2DB;Trusted_Connection=True;TrustServerCertificate=True;
```

Si SQL Server está en otra instancia (por ejemplo `.\SQLEXPRESS`), crear el archivo de texto `%AppData%\CajaRuralV2\conexion.txt` con una sola línea con la cadena de conexión correcta, por ejemplo:

```
Server=.\SQLEXPRESS;Database=CajaRuralV2DB;Trusted_Connection=True;TrustServerCertificate=True;
```

## Instalación en otra computadora (despliegue)

1. En la computadora de destino, instalar SQL Server y ejecutar `01_CrearBaseDeDatos_V2.sql`.
2. En la computadora de desarrollo, publicar el programa:
   ```
   dotnet publish -c Release -r win-x64 --self-contained false -o publicar
   ```
3. Copiar la carpeta `publicar` a la computadora de destino. Allí deben estar instalados el **.NET 10 Desktop Runtime**, el **ASP.NET Core Runtime 10** y el **WebView2 Runtime**.
4. Ejecutar `CajaRuralV2.exe` dentro de esa carpeta.
5. Si hace falta, crear `%AppData%\CajaRuralV2\conexion.txt` (ver arriba).

## Primer uso del sistema

1. Ingresar con un usuario y cambiar su contraseña en **Usuarios**.
2. En **Libro de caja**, registrar el capital inicial de la caja (origen "Capital inicial"). Los saldos anteriores de aportaciones y ahorros se registran como "Ajuste".
3. En **Socios y clientes**, registrar a los socios y a los particulares.
4. Para vender: **Jornada de venta** (abrir) > **Registrar ticket** > **Jornada de venta** (gastos y cerrar).
5. Para un préstamo: **Solicitar préstamo** (Secretaria) > **Aprobar préstamo** (Comité de crédito) > **Desembolsar préstamo** (Tesorera) > **Registrar pago**.

## Roles

El rol se elige al ingresar. Cada pantalla define quién la ve y quién puede cambiar datos; el servidor lo comprueba en cada petición.

| Rol | Qué hace |
| --- | --- |
| Presidente y Vicepresidente | Ven todo; administran usuarios y la bitácora |
| Secretaria | Lleva el control: ventas, solicitudes, pagos, socios y caja |
| Tesorera | Ventas, pagos, aportaciones y caja; entrega el dinero de los préstamos |
| Comité de crédito | Aprueba o rechaza las solicitudes con el visto bueno de los socios |

La matriz completa está en `PERMISOS.md`.

## Reglas del negocio

- Las ventas se registran **ticket por ticket** dentro de una jornada. Al cerrarla, solo la **ganancia** (ventas menos gastos) entra al libro de caja.
- Préstamos: interés mensual de **3 % para socios** y **4 % para particulares**, calculado sobre el **saldo** de capital. Mora de **3 %** por pago atrasado.
- Cada pago se reparte: primero mora, luego interés y el resto a capital.
- Requisitos de la solicitud: garantía que cubra el monto y fiador distinto del cliente.
- El sistema no usa contabilidad de partida doble.

## Seguridad

- Contraseñas guardadas con **PBKDF2** con sal (100,000 iteraciones); nunca en texto.
- Bloqueo de 15 minutos tras 3 intentos fallidos.
- Permisos por rol comprobados en el servidor.
- **Bitácora** de las acciones importantes.
- Cierre de jornada, entrega de préstamo y pagos se ejecutan en **transacciones**.

## Estructura del repositorio

```
01_CrearBaseDeDatos_V2.sql   Script de la base de datos (15 tablas y vistas)
CajaRuralV2.csproj           Proyecto
Program.cs, Ventana.cs       Arranque y ventana de escritorio (WebView2)
Servidor.cs                  Servidor local interno
Api/                         Endpoints por módulo
Servicios/                   Reglas del negocio
Datos/                       Acceso a SQL Server
Dominio/                     Roles, sesión y errores de negocio
wwwroot/                     Pantallas (HTML, CSS y JavaScript)
  recaudacion/  credito/  control/
PERMISOS.md                  Matriz de permisos por rol
```

## Equipo

| Integrante | Parte desarrollada |
| --- | --- |
| Jenifer | Parte 1: núcleo del sistema (ingreso, roles, seguridad, base de datos y pantalla de inicio) y módulo **Recaudación** |
| Compañero 2 | Parte 2: módulo **Crédito** (solicitud, aprobación, desembolso, pagos y estado de cuenta) |
| Compañero 3 | Parte 3: módulo **Control** (socios, aportaciones, libro de caja, reportes, panel, usuarios y bitácora) |

## Estado

Las funcionalidades están implementadas. Pendientes: pruebas de caja negra, manual de usuario y documentación técnica; y como mejoras futuras, retiros de ahorro, respaldos automáticos y exportación de reportes a PDF.
