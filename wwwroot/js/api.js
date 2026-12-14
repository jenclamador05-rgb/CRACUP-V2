/* ============================================================
   Api: comunicación con el servidor local.
     const datos = await Api.get('recaudacion/jornada-actual');
     await Api.post('credito/abonos', { idPrestamo: 3, monto: 500 });
   Si algo sale mal, la promesa falla y err.message trae el texto para el usuario.

   ============================================================ */
const Api = {
  async get(ruta)         { return this._pedir('GET', ruta); },
  async post(ruta, datos) { return this._pedir('POST', ruta, datos); },

  async _pedir(metodo, ruta, datos) {
    let resp;
    try {
      resp = await fetch('/api/' + ruta, {
        method: metodo,
        headers: datos !== undefined ? { 'Content-Type': 'application/json' } : {},
        body: datos !== undefined ? JSON.stringify(datos) : undefined
      });
    } catch (e) {
      throw new Error('No se pudo comunicar con el programa.');
    }

    let cuerpo = null;
    try { cuerpo = await resp.json(); } catch (e) { /* sin cuerpo */ }

    if (resp.status === 401 && !location.pathname.endsWith('login.html') && ruta !== 'sistema/login') {
      location.href = '/login.html';           // la sesión se perdió
      throw new Error('Debe iniciar sesión.');
    }
    if (!resp.ok) throw new Error((cuerpo && cuerpo.mensaje) || 'Ocurrió un error.');
    return cuerpo;
  }
};
