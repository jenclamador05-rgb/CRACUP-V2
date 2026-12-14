/* Ayudas de pantalla, comunes a todos los ciclos */
const UI = {
  /** Escapa texto que viene de la base de datos antes de ponerlo en HTML. SIEMPRE usarlo. */
  esc(t) {
    return String(t ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  },
  lempiras(n) {
    return 'L. ' + Number(n ?? 0).toLocaleString('es-HN', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
  },
  fecha(v) {
    if (!v) return '';
    const d = new Date(v);
    return isNaN(d) ? '' : d.toLocaleDateString('es-HN', { day: '2-digit', month: '2-digit', year: 'numeric' });
  },
  fechaHora(v) {
    if (!v) return '';
    const d = new Date(v);
    return isNaN(d) ? '' : d.toLocaleString('es-HN', { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' });
  },
  /** Fecha de hoy como aaaa-mm-dd (para los campos de fecha) */
  hoy() {
    const d = new Date();
    return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
  },
  /** Etiqueta de color para estados: UI.estado('Activo') */
  estado(t) {
    const verde = ['Activo', 'Aprobado', 'Pagado', 'Valido', 'Abierta'];
    const malo = ['Rechazado', 'Anulado'];
    const clase = verde.includes(t) ? 'ok' : malo.includes(t) ? 'malo' : 'alerta';
    return `<span class="chip ${clase}">${UI.esc(t)}</span>`;
  },
  /**
   * UI.tabla([{campo:'socio', titulo:'Socio'}, {campo:'monto', titulo:'Monto', tipo:'lempiras'}], filas, 'Sin datos')
   * tipos: 'num', 'lempiras', 'fecha', 'fechahora', 'estado', 'bool' (o nada = texto)
   * Una columna puede llevar render: fila => '<button>...</button>' (ese HTML debe escapar lo que venga de la base con UI.esc)
   */
  tabla(columnas, filas, vacio = 'Sin datos.') {
    if (!filas || filas.length === 0) return `<p class="tabla-vacia">${UI.esc(vacio)}</p>`;
    const celda = (c, f) => {
      if (c.render) return `<td class="${c.clase || ''}">${c.render(f)}</td>`;
      const v = f[c.campo];
      if (c.tipo === 'lempiras')  return `<td class="num">${UI.lempiras(v)}</td>`;
      if (c.tipo === 'num')       return `<td class="num">${UI.esc(v)}</td>`;
      if (c.tipo === 'fecha')     return `<td>${UI.fecha(v)}</td>`;
      if (c.tipo === 'fechahora') return `<td>${UI.fechaHora(v)}</td>`;
      if (c.tipo === 'estado')    return `<td>${UI.estado(v)}</td>`;
      if (c.tipo === 'bool')      return `<td>${v ? 'Sí' : 'No'}</td>`;
      return `<td>${UI.esc(v)}</td>`;
    };
    const cab = columnas.map(c => `<th class="${c.tipo === 'lempiras' || c.tipo === 'num' ? 'num' : ''}">${UI.esc(c.titulo)}</th>`).join('');
    const cuerpo = filas.map(f => `<tr>${columnas.map(c => celda(c, f)).join('')}</tr>`).join('');
    return `<div class="tabla-wrap"><table class="tabla"><thead><tr>${cab}</tr></thead><tbody>${cuerpo}</tbody></table></div>`;
  },
  /** Mensaje de éxito o error dentro de un elemento: UI.aviso('#mensaje', 'Guardado', true) */
  aviso(destino, texto, bien) {
    const el = typeof destino === 'string' ? document.querySelector(destino) : destino;
    if (!el) return;
    el.className = texto ? (bien ? 'aviso-ok' : 'aviso-error') : '';
    el.textContent = texto || '';
    if (texto) el.scrollIntoView({ block: 'nearest', behavior: 'smooth' });
  },
  /** Llena un <select>: UI.opciones('#cliente', lista, 'IdCliente', f => f.Nombres, 'Elija…') */
  opciones(destino, lista, campoValor, texto, vacio) {
    const el = typeof destino === 'string' ? document.querySelector(destino) : destino;
    el.innerHTML = (vacio ? `<option value="">${UI.esc(vacio)}</option>` : '') +
      lista.map(x => `<option value="${UI.esc(x[campoValor])}">${UI.esc(texto(x))}</option>`).join('');
  },
  /** Para botones que llaman al servidor: bloquea el botón mientras trabaja y muestra el error si falla. */
  async accion(boton, destinoMensaje, tarea) {
    if (boton) boton.disabled = true;
    try { return await tarea(); }
    catch (e) { UI.aviso(destinoMensaje, e.message, false); }
    finally { if (boton) boton.disabled = false; }
  },
  /** Descarga una tabla como archivo que abre Excel */
  csv(nombre, columnas, filas) {
    const linea = a => a.map(v => `"${String(v ?? '').replace(/"/g, '""')}"`).join(',');
    const texto = [linea(columnas.map(c => c.titulo)), ...filas.map(f => linea(columnas.map(c => f[c.campo])))].join('\r\n');
    const a = document.createElement('a');
    a.href = URL.createObjectURL(new Blob(['﻿' + texto], { type: 'text/csv;charset=utf-8' }));
    a.download = nombre;
    a.click();
  }
};
