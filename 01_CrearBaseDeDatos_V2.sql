/* =====================================================================
   CRACUP – VERSIÓN 2
   Caja Rural de Ahorro y Crédito Unión de Productores
   Base de datos: CajaRuralV2DB   (SQL Server)

   Ejecutar completo en SSMS (F5). Se puede volver a ejecutar: borra y
   recrea la base. ¡Cuidado, borra los datos!

   De dónde sale el dinero de la caja (todo pasa por LibroCaja):
     + Ganancia de las ventas de cada jornada (ventas - gastos)
     + Aportaciones mensuales de los socios (L. 200 c/u)
     + Ahorros de los socios
     + Abonos de los préstamos (capital, interés y mora)
     - Préstamos desembolsados
   El saldo de la caja = suma de entradas - suma de salidas.

   Venta "ticket por ticket":
     Jornada (sábado/domingo) -> Tickets -> TicketDetalle (productos)
   Al CERRAR la jornada entra a caja solo la GANANCIA (ventas - gastos).
   ===================================================================== */

USE master;
GO
IF DB_ID('CajaRuralV2DB') IS NOT NULL
BEGIN
    ALTER DATABASE CajaRuralV2DB SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
    DROP DATABASE CajaRuralV2DB;
END
GO
CREATE DATABASE CajaRuralV2DB;
GO
USE CajaRuralV2DB;
GO

/* ------------------------------------------------------------------ */
/* 1. SEGURIDAD                                                        */
/* ------------------------------------------------------------------ */
CREATE TABLE Roles (
    IdRol   INT          NOT NULL PRIMARY KEY,
    Nombre  NVARCHAR(30) NOT NULL UNIQUE
);

CREATE TABLE Usuarios (
    IdUsuario         INT IDENTITY(1,1) PRIMARY KEY,
    IdRol             INT           NOT NULL REFERENCES Roles(IdRol),
    NombreUsuario     NVARCHAR(40)  NOT NULL UNIQUE,
    NombreCompleto    NVARCHAR(100) NOT NULL,
    ClaveHash         NVARCHAR(300) NOT NULL,          -- PBKDF2: iteraciones.salt.hash
    Activo            BIT           NOT NULL DEFAULT 1,
    IntentosFallidos  INT           NOT NULL DEFAULT 0,
    BloqueadoHasta    DATETIME2     NULL,
    FechaCreacion     DATETIME2     NOT NULL DEFAULT SYSDATETIME()
);

CREATE TABLE Bitacora (
    IdBitacora  BIGINT IDENTITY(1,1) PRIMARY KEY,
    FechaHora   DATETIME2      NOT NULL DEFAULT SYSDATETIME(),
    IdUsuario   INT            NULL REFERENCES Usuarios(IdUsuario),
    Usuario     NVARCHAR(40)   NULL,
    Modulo      NVARCHAR(40)   NOT NULL,
    Accion      NVARCHAR(80)   NOT NULL,
    Detalle     NVARCHAR(400)  NULL
);

/* ------------------------------------------------------------------ */
/* 2. CONFIGURACIÓN                                                    */
/* ------------------------------------------------------------------ */
CREATE TABLE Parametros (
    Clave        NVARCHAR(40)  NOT NULL PRIMARY KEY,
    Valor        NVARCHAR(100) NOT NULL,
    Descripcion  NVARCHAR(200) NULL
);

/* ------------------------------------------------------------------ */
/* 3. CLIENTES (socios y particulares) Y PRODUCTOS                     */
/* ------------------------------------------------------------------ */
-- Los préstamos se hacen a socios (3 % mensual) y a particulares (4 % mensual).
CREATE TABLE Clientes (
    IdCliente     INT IDENTITY(1,1) PRIMARY KEY,
    Identidad     NVARCHAR(15)  NOT NULL UNIQUE,       -- 0801-1990-12345
    Nombres       NVARCHAR(80)  NOT NULL,
    Apellidos     NVARCHAR(80)  NOT NULL,
    Telefono      NVARCHAR(20)  NULL,
    Direccion     NVARCHAR(200) NULL,
    EsSocio       BIT           NOT NULL DEFAULT 0,    -- 1 = socio, 0 = particular
    FechaIngreso  DATE          NOT NULL DEFAULT CAST(SYSDATETIME() AS DATE),
    Activo        BIT           NOT NULL DEFAULT 1
);

CREATE TABLE Productos (
    IdProducto     INT IDENTITY(1,1) PRIMARY KEY,
    Nombre         NVARCHAR(80)  NOT NULL UNIQUE,
    PrecioSugerido DECIMAL(12,2) NOT NULL CHECK (PrecioSugerido >= 0),
    Activo         BIT           NOT NULL DEFAULT 1
);

/* ------------------------------------------------------------------ */
/* 4. CICLO RECAUDACIÓN: jornada -> tickets / gastos                   */
/* ------------------------------------------------------------------ */
CREATE TABLE Jornadas (
    IdJornada          INT IDENTITY(1,1) PRIMARY KEY,
    Fecha              DATE          NOT NULL,
    Descripcion        NVARCHAR(100) NULL,                -- "Sábado"
    Estado             NVARCHAR(10)  NOT NULL DEFAULT 'Abierta'
                       CHECK (Estado IN ('Abierta','Cerrada')),
    IdUsuarioApertura  INT           NOT NULL REFERENCES Usuarios(IdUsuario),
    FechaApertura      DATETIME2     NOT NULL DEFAULT SYSDATETIME(),
    IdUsuarioCierre    INT           NULL REFERENCES Usuarios(IdUsuario),
    FechaCierre        DATETIME2     NULL,
    TotalVentas        DECIMAL(12,2) NULL,                -- se guardan al cerrar
    TotalGastos        DECIMAL(12,2) NULL,
    Ganancia           DECIMAL(12,2) NULL                 -- lo que entra a caja
);
-- Solo puede existir UNA jornada abierta a la vez
CREATE UNIQUE INDEX UX_Jornada_Unica_Abierta ON Jornadas(Estado) WHERE Estado = 'Abierta';

CREATE TABLE Tickets (
    IdTicket          INT IDENTITY(1,1) PRIMARY KEY,
    IdJornada         INT           NOT NULL REFERENCES Jornadas(IdJornada),
    Numero            INT           NOT NULL,             -- 1, 2, 3... dentro de la jornada
    FechaHora         DATETIME2     NOT NULL DEFAULT SYSDATETIME(),
    Cliente           NVARCHAR(80)  NULL,
    Total             DECIMAL(12,2) NOT NULL CHECK (Total >= 0),
    Estado            NVARCHAR(10)  NOT NULL DEFAULT 'Valido' CHECK (Estado IN ('Valido','Anulado')),
    MotivoAnulacion   NVARCHAR(200) NULL,
    IdUsuario         INT           NOT NULL REFERENCES Usuarios(IdUsuario),
    CONSTRAINT UQ_Ticket_Numero UNIQUE (IdJornada, Numero)
);

CREATE TABLE TicketDetalle (
    IdDetalle       INT IDENTITY(1,1) PRIMARY KEY,
    IdTicket        INT           NOT NULL REFERENCES Tickets(IdTicket),
    IdProducto      INT           NOT NULL REFERENCES Productos(IdProducto),
    Cantidad        INT           NOT NULL CHECK (Cantidad > 0),
    PrecioUnitario  DECIMAL(12,2) NOT NULL CHECK (PrecioUnitario >= 0),
    Subtotal        AS (Cantidad * PrecioUnitario) PERSISTED
);

-- Gastos de la jornada (ingredientes, gas, etc.). Se restan de las ventas al cerrar.
CREATE TABLE GastosJornada (
    IdGasto     INT IDENTITY(1,1) PRIMARY KEY,
    IdJornada   INT           NOT NULL REFERENCES Jornadas(IdJornada),
    Concepto    NVARCHAR(120) NOT NULL,
    Monto       DECIMAL(12,2) NOT NULL CHECK (Monto > 0),
    IdUsuario   INT           NOT NULL REFERENCES Usuarios(IdUsuario)
);

/* ------------------------------------------------------------------ */
/* 5. APORTACIONES Y AHORROS DE LOS SOCIOS                             */
/* ------------------------------------------------------------------ */
-- Aportación mensual (L. 200) y ahorro. Cada registro también entra al LibroCaja (transacción).
CREATE TABLE AportesSocio (
    IdAporte    INT IDENTITY(1,1) PRIMARY KEY,
    IdCliente   INT           NOT NULL REFERENCES Clientes(IdCliente),   -- debe ser socio
    Tipo        NVARCHAR(12)  NOT NULL CHECK (Tipo IN ('Aportacion','Ahorro')),
    Fecha       DATE          NOT NULL DEFAULT CAST(SYSDATETIME() AS DATE),
    Monto       DECIMAL(12,2) NOT NULL CHECK (Monto > 0),
    IdUsuario   INT           NOT NULL REFERENCES Usuarios(IdUsuario)
);

/* ------------------------------------------------------------------ */
/* 6. CICLO CRÉDITO                                                    */
/*    Solicitud -> comité de crédito -> visto bueno de los socios      */
/*    -> desembolso (tesorera) -> cargos y abonos                      */
/* ------------------------------------------------------------------ */
CREATE TABLE Prestamos (
    IdPrestamo           INT IDENTITY(1,1) PRIMARY KEY,
    IdCliente            INT           NOT NULL REFERENCES Clientes(IdCliente),
    Monto                DECIMAL(12,2) NOT NULL CHECK (Monto > 0),
    TasaMensual          DECIMAL(5,2)  NOT NULL CHECK (TasaMensual >= 0),   -- 3 socio, 4 particular
    PlazoMeses           INT           NOT NULL CHECK (PlazoMeses >= 1),    -- el que pida el cliente
    FechaSolicitud       DATE          NOT NULL DEFAULT CAST(SYSDATETIME() AS DATE),
    Estado               NVARCHAR(15)  NOT NULL DEFAULT 'Solicitado'
                         CHECK (Estado IN ('Solicitado','Aprobado','Rechazado','Activo','Pagado')),
    -- Requisitos: documento y fiador; la garantía debe valer el préstamo
    Garantia             NVARCHAR(200) NOT NULL,
    ValorGarantia        DECIMAL(12,2) NOT NULL CHECK (ValorGarantia >= 0),
    FiadorNombre         NVARCHAR(120) NOT NULL,
    FiadorIdentidad      NVARCHAR(15)  NOT NULL,
    FiadorTelefono       NVARCHAR(20)  NULL,
    -- Aprobación
    FechaComite          DATE          NULL,        -- decisión del comité de crédito
    IdUsuarioComite      INT           NULL REFERENCES Usuarios(IdUsuario),
    FechaVistoBueno      DATE          NULL,        -- visto bueno de todos los socios
    -- Desembolso
    FechaDesembolso      DATE          NULL,
    IdUsuarioDesembolsa  INT           NULL REFERENCES Usuarios(IdUsuario),
    IdUsuarioSolicita    INT           NOT NULL REFERENCES Usuarios(IdUsuario),
    Observacion          NVARCHAR(200) NULL
);

-- Lo que el cliente DEBE. El interés de cada mes se calcula sobre el saldo de capital
-- que queda (si abona a capital, el mes siguiente paga menos). La mora es otro cargo.
CREATE TABLE Cargos (
    IdCargo           INT IDENTITY(1,1) PRIMARY KEY,
    IdPrestamo        INT           NOT NULL REFERENCES Prestamos(IdPrestamo),
    NumeroCuota       INT           NOT NULL,
    Tipo              NVARCHAR(10)  NOT NULL CHECK (Tipo IN ('Capital','Interes','Mora')),
    FechaVencimiento  DATE          NOT NULL,
    Monto             DECIMAL(12,2) NOT NULL CHECK (Monto >= 0)
);

-- Lo que el cliente PAGÓ, separado en capital / interés / mora.
-- Puede pagar antes del plazo o abonar de más a capital.
CREATE TABLE Abonos (
    IdAbono       INT IDENTITY(1,1) PRIMARY KEY,
    IdPrestamo    INT           NOT NULL REFERENCES Prestamos(IdPrestamo),
    Fecha         DATE          NOT NULL DEFAULT CAST(SYSDATETIME() AS DATE),
    MontoCapital  DECIMAL(12,2) NOT NULL DEFAULT 0 CHECK (MontoCapital >= 0),
    MontoInteres  DECIMAL(12,2) NOT NULL DEFAULT 0 CHECK (MontoInteres >= 0),
    MontoMora     DECIMAL(12,2) NOT NULL DEFAULT 0 CHECK (MontoMora    >= 0),
    Monto         AS (MontoCapital + MontoInteres + MontoMora) PERSISTED,
    Comprobante   NVARCHAR(30)  NULL,
    IdUsuario     INT           NOT NULL REFERENCES Usuarios(IdUsuario),
    CONSTRAINT CK_Abono_Positivo CHECK (MontoCapital + MontoInteres + MontoMora > 0)
);

/* ------------------------------------------------------------------ */
/* 7. CICLO CONTROL: libro de caja (un solo lugar para todo el dinero) */
/* ------------------------------------------------------------------ */
CREATE TABLE LibroCaja (
    IdMovimiento  INT IDENTITY(1,1) PRIMARY KEY,
    FechaHora     DATETIME2     NOT NULL DEFAULT SYSDATETIME(),
    Concepto      NVARCHAR(150) NOT NULL,
    Entrada       DECIMAL(12,2) NOT NULL DEFAULT 0 CHECK (Entrada >= 0),
    Salida        DECIMAL(12,2) NOT NULL DEFAULT 0 CHECK (Salida  >= 0),
    Origen        NVARCHAR(20)  NOT NULL
                  CHECK (Origen IN ('CapitalInicial','Jornada','Aportacion','Ahorro','Desembolso','Abono','Ajuste')),
    IdOrigen      INT           NULL,        -- IdJornada, IdAporte, IdPrestamo o IdAbono según Origen
    IdUsuario     INT           NOT NULL REFERENCES Usuarios(IdUsuario),
    -- cada movimiento es una entrada O una salida, nunca las dos ni ninguna
    CONSTRAINT CK_Libro_UnLado CHECK ((Entrada > 0 AND Salida = 0) OR (Salida > 0 AND Entrada = 0))
);
GO

/* ------------------------------------------------------------------ */
/* 8. VISTAS (lo que consultan las pantallas y los reportes)           */
/* ------------------------------------------------------------------ */

-- Libro de caja con saldo acumulado
CREATE VIEW vw_LibroCaja AS
SELECT  m.IdMovimiento, m.FechaHora, m.Concepto, m.Entrada, m.Salida, m.Origen, m.IdOrigen,
        u.NombreUsuario AS Usuario,
        SUM(m.Entrada - m.Salida) OVER (ORDER BY m.FechaHora, m.IdMovimiento
                                        ROWS UNBOUNDED PRECEDING) AS Saldo
FROM    LibroCaja m
JOIN    Usuarios u ON u.IdUsuario = m.IdUsuario;
GO

-- Saldo actual de la caja (una fila)
CREATE VIEW vw_SaldoCaja AS
SELECT ISNULL(SUM(Entrada - Salida), 0) AS Saldo FROM LibroCaja;
GO

-- Ventas, gastos y ganancia por jornada (solo tickets válidos)
CREATE VIEW vw_TotalJornada AS
SELECT  j.IdJornada, j.Fecha, j.Descripcion, j.Estado,
        v.Tickets,
        v.Total                  AS Total,        -- ventas
        g.Gastos,
        v.Total - g.Gastos       AS Ganancia
FROM    Jornadas j
OUTER APPLY (SELECT COUNT(*) AS Tickets, ISNULL(SUM(Total), 0) AS Total
             FROM Tickets WHERE IdJornada = j.IdJornada AND Estado = 'Valido') v
OUTER APPLY (SELECT ISNULL(SUM(Monto), 0) AS Gastos
             FROM GastosJornada WHERE IdJornada = j.IdJornada) g;
GO

-- Aportaciones y ahorros acumulados por socio
CREATE VIEW vw_SaldosSocio AS
SELECT  c.IdCliente, c.Nombres + ' ' + c.Apellidos AS Socio,
        ISNULL(SUM(CASE WHEN a.Tipo = 'Aportacion' THEN a.Monto END), 0) AS Aportaciones,
        ISNULL(SUM(CASE WHEN a.Tipo = 'Ahorro'     THEN a.Monto END), 0) AS Ahorros
FROM    Clientes c
LEFT JOIN AportesSocio a ON a.IdCliente = c.IdCliente
WHERE   c.EsSocio = 1
GROUP BY c.IdCliente, c.Nombres, c.Apellidos;
GO

-- Situación de cada préstamo desembolsado:
--   SaldoCapital = lo que falta pagar del préstamo (base para el interés del mes siguiente)
--   Cargado      = todo lo que debe (capital + interés + mora) hasta hoy
--   Abonado      = todo lo que ha pagado
--   Saldo        = Cargado - Abonado
--   Vencido      = lo que ya debía pagar a hoy y todavía no ha pagado
CREATE VIEW vw_SituacionPrestamo AS
SELECT  p.IdPrestamo, p.IdCliente,
        c.Nombres + ' ' + c.Apellidos AS Cliente,
        c.EsSocio,
        p.Monto, p.TasaMensual, p.PlazoMeses, p.Estado, p.FechaDesembolso,
        p.Monto - ISNULL(a.Capital, 0)                AS SaldoCapital,
        ISNULL(g.Total, 0)                            AS Cargado,
        ISNULL(a.Total, 0)                            AS Abonado,
        ISNULL(g.Total, 0) - ISNULL(a.Total, 0)       AS Saldo,
        CASE WHEN ISNULL(g.Vencido, 0) - ISNULL(a.Total, 0) > 0
             THEN ISNULL(g.Vencido, 0) - ISNULL(a.Total, 0) ELSE 0 END AS Vencido
FROM    Prestamos p
JOIN    Clientes c ON c.IdCliente = p.IdCliente
OUTER APPLY (SELECT SUM(Monto) AS Total,
                    SUM(CASE WHEN FechaVencimiento <= CAST(SYSDATETIME() AS DATE) THEN Monto ELSE 0 END) AS Vencido
             FROM Cargos WHERE IdPrestamo = p.IdPrestamo) g
OUTER APPLY (SELECT SUM(Monto) AS Total, SUM(MontoCapital) AS Capital
             FROM Abonos WHERE IdPrestamo = p.IdPrestamo) a
WHERE   p.Estado IN ('Activo','Pagado');
GO

/* ------------------------------------------------------------------ */
/* 9. DATOS INICIALES                                                  */
/* ------------------------------------------------------------------ */
INSERT INTO Roles (IdRol, Nombre) VALUES
 (1,'Presidente'), (2,'Vicepresidente'), (3,'Secretaria'), (4,'Tesorera'), (5,'Comité');

-- Datos confirmados por Ada (CRACUP), diciembre 2026
INSERT INTO Parametros (Clave, Valor, Descripcion) VALUES
 ('Organizacion',      'CRACUP', 'Nombre corto que se muestra en el sistema.'),
 ('NombreOficial',     'Caja Rural de Ahorro y Crédito Unión de Productores', 'Nombre oficial.'),
 ('TasaSocio',         '3',   'Interés mensual (%) para socios, sobre el saldo de capital.'),
 ('TasaParticular',    '4',   'Interés mensual (%) para particulares, sobre el saldo de capital.'),
 ('TasaMora',          '3',   'Recargo por mora (%). Confirmar con Ada si es sobre la cuota atrasada o sobre el saldo.'),
 ('AporteMensual',     '200', 'Aportación mensual por socio (L.).'),
 ('CapitalInicial',    '6000','Con lo que empezó la caja (L.).');

INSERT INTO Productos (Nombre, PrecioSugerido) VALUES
 ('Tacos de pollo', 30), ('Tacos de papa', 20), ('Tajaditas', 30),
 ('Pupusas (orden)', 45), ('Pollo chuco pequeño', 60), ('Pollo chuco grande', 100), ('Fresco natural', 15);
GO

/* El usuario inicial (presidente / Admin123*) lo crea el programa la primera
   vez que arranca, porque la contraseña se guarda cifrada. */
PRINT 'Base de datos CajaRuralV2DB creada correctamente.';
GO
