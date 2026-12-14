# CRACUP V2 – cómo ejecutarlo desde Visual Studio

1. Abrir **SQL Server Management Studio**, abrir `01_CrearBaseDeDatos_V2.sql` y ejecutarlo completo (crea la base `CajaRuralV2DB`).
2. En Visual Studio: **Archivo > Abrir > Proyecto o solución** y elegir `CajaRuralV2.csproj`.
3. Presionar **F5** (o Ctrl+F5). Se abre la ventana del sistema.
4. Primer ingreso. Al arrancar con la base vacía el programa crea un usuario por rol:

   | Rol | Usuario | Contraseña |
   |---|---|---|
   | Presidente | `presidente` | `Presi2026*` |
   | Vicepresidente | `vicepresidente` | `Vice2026*` |
   | Secretaria | `secretaria` | `Secre2026*` |
   | Tesorera | `tesorera` | `Tesor2026*` |
   | Comité de crédito | `comite` | `Comite2026*` |

   Son claves de arranque: cada persona debe cambiar la suya en Usuarios (Editar / nueva contraseña) al recibir el sistema.
5. Si SQL Server no es la instancia por defecto (`.`), crear `%AppData%\CajaRuralV2\conexion.txt` con la cadena de conexión.

Requisitos: .NET 10 SDK (carga de trabajo "Desarrollo de escritorio con .NET" en Visual Studio), SQL Server y WebView2 Runtime.
