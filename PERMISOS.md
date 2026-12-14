# Quién ve y quién cambia (CRACUP V2)

Roles según Ada: Presidente, Vicepresidente, Secretaria, Tesorera y Comité de crédito.
**Ver** = la tarjeta aparece en el inicio. **Cambiar** = puede guardar o anular. Quien solo ve, ve la etiqueta "Solo ver".

| Tarea | Presidente | Vicepresidente | Secretaria | Tesorera | Comité |
|---|:-:|:-:|:-:|:-:|:-:|
| Abrir jornada / Registrar ticket / Registrar gastos / Cerrar jornada | cambia | cambia | cambia | cambia | — |
| Historial de jornadas | ve | ve | ve | ve | — |
| Solicitar préstamo (la Secretaria ayuda al cliente) | cambia | cambia | **cambia** | ve | ve |
| **Aprobar préstamo** (comité + visto bueno de socios) | ve | ve | ve | ve | **cambia** |
| **Desembolsar préstamo** (entrega y anota el dinero) | ve | ve | ve | **cambia** | ve |
| Registrar abono | cambia | cambia | cambia | cambia | — |
| Estado de cuenta del cliente | ve | ve | ve | ve | ve |
| Socios y clientes | cambia | cambia | cambia | ve | ve |
| Aportaciones y ahorros | cambia | cambia | cambia | cambia | — |
| Libro de caja / Reportes | ve | ve | ve | ve | — |
| Usuarios | cambia | cambia | — | — | — |
| Bitácora | ve | ve | — | — | — |
| Indicadores del inicio (saldo, jornada, préstamos) | sí | sí | sí | sí | no |

> Supuesto por confirmar: Presidente y Vicepresidente supervisan (ven todo y administran usuarios), pero **no** aprueban préstamos: eso es del Comité, según Ada.

## Reglas de negocio (confirmadas por Ada)
- Interés mensual sobre el **saldo de capital**: 3 % a socios, 4 % a particulares. Si abonan a capital, el mes siguiente pagan menos.
- Mora: 3 % adicional. Pago cada mes; se puede pagar antes del plazo.
- Sin monto mínimo ni máximo (histórico L. 3,000 a L. 150,000), siempre que **haya fondos en caja** y **la garantía valga el préstamo**.
- Requisitos: documento y fiador.
- Flujo: Solicitado → Aprobado (comité + visto bueno de socios) → Activo (desembolso por la Tesorera) → Pagado.
- Ventas: ticket por ticket en cada jornada. Al cerrar, entra a caja solo la **ganancia** (ventas − gastos).

## Cómo se aplica (para el equipo)
1. En la clase de tu ciclo (`Api/ApiXxx.cs`), cada `Tarea(...)` lleva dos listas: quién la ve y quién la cambia. Listas listas para usar: `Permisos.Administracion`, `Control`, `Gestion`, `Comite`, `Tesoreria`, `Todos`, `Nadie`.
2. **Cada endpoint** lleva su filtro: `g.MapPost("/tickets", ...).Roles(Permisos.Gestion);`. Esto es lo que de verdad protege.
3. En tu pantalla, si `yo.rol` no puede cambiar, oculta los botones de guardar (comodidad; la seguridad está en el paso 2).
4. El rol se elige en el login, pero el servidor comprueba que sea el rol real del usuario.
