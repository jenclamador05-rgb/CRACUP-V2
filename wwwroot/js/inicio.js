(async () => {
  try {
    const yo = await Layout.iniciar();
    document.getElementById('saludo').textContent = `Hola, ${yo.nombre}`;

    const tareas = await Api.get('sistema/tareas');
    // El Comité no ve los indicadores de caja: solo sus tarjetas
    const estado = yo.rol === 'Comité' ? null : await Api.get('sistema/estado');

    // Indicadores
    const j = estado && estado.jornada;
    if (estado) document.getElementById('kpis').innerHTML = `
      <div class="kpi"><small>Saldo de la caja</small><strong>${UI.lempiras(estado.saldoCaja)}</strong><span>Dinero disponible</span></div>
      <div class="kpi ${j ? '' : 'aviso'}"><small>Jornada de venta</small>
        <strong>${j ? UI.lempiras(j.Total) : 'Sin jornada'}</strong>
        <span>${j ? `${UI.esc(j.Tickets)} tickets · ${UI.fecha(j.Fecha)}` : 'No hay una jornada abierta'}</span></div>
      <div class="kpi"><small>Préstamos activos</small><strong>${UI.esc(estado.prestamosActivos)}</strong><span>En cobro</span></div>
      <div class="kpi ${estado.solicitudesPendientes ? 'aviso' : ''}"><small>Solicitudes pendientes</small><strong>${UI.esc(estado.solicitudesPendientes)}</strong><span>Esperando decisión</span></div>`;

    // Tareas agrupadas por ciclo
    const ciclos = {};
    tareas.forEach(t => (ciclos[t.ciclo] ||= []).push(t));
    document.getElementById('tareas').innerHTML = Object.entries(ciclos).map(([nombre, lista]) => `
      <section class="ciclo">
        <h2>${UI.esc(nombre)}</h2>
        <div class="tareas">
          ${lista.map(t => `<a class="tarea" href="${UI.esc(t.ruta)}"><strong>${UI.esc(t.titulo)}${t.soloLectura ? ' <em class="chip">Solo ver</em>' : ''}</strong><span>${UI.esc(t.descripcion)}</span></a>`).join('')}
        </div>
      </section>`).join('');
  } catch (err) {
    if (err.message !== 'Sin sesión' && err.message !== 'Debe iniciar sesión.')
      document.getElementById('tareas').innerHTML = `<p class="error-caja">${UI.esc(err.message)}</p>`;
  }
})();
