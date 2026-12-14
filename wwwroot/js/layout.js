/* ============================================================
   Layout: barra superior compartida por todas las pantallas internas.
   En cada página:
     <body>
       <div id="barra"></div>
       <main class="contenido"> ... </main>
       <script src="/js/api.js"></script><script src="/js/ui.js"></script><script src="/js/layout.js"></script>
       <script> Layout.iniciar('Registrar ticket').then(yo => { ... tu código ... }); </script>
   Devuelve el usuario ({usuario, nombre, rol}) para que sepas qué mostrar u ocultar.
   (El servidor SIEMPRE vuelve a comprobar el rol; ocultar botones es solo comodidad.)
   ============================================================ */
const Layout = {
  async iniciar(titulo) {
    const yo = await Api.get('sistema/yo');
    const raiz = document.getElementById('barra');

    raiz.outerHTML = `
      <header class="barra">
        <a class="barra-marca" href="/inicio.html">
          <span class="logo"><svg viewBox="0 0 24 24" fill="none" stroke="#111" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="12" r="9"/><path d="M12 6.5v11M9.2 9.4c0-1.1 1.2-1.7 2.8-1.7s2.8.7 2.8 1.9c0 2.5-5.6 1.3-5.6 4 0 1.2 1.2 1.9 2.8 1.9s2.8-.7 2.8-1.7"/></svg></span>
          CRACUP${titulo ? `<span class="barra-ruta">/ ${UI.esc(titulo)}</span>` : ''}
        </a>
        <div class="barra-usuario">
          <div class="quien"><strong>${UI.esc(yo.nombre)}</strong><span>${UI.esc(yo.rol)}</span></div>
          <button class="boton-secundario" id="btn-salir">Salir</button>
        </div>
      </header>`;

    document.getElementById('btn-salir').addEventListener('click', async () => {
      try { await Api.post('sistema/logout', {}); } catch (e) { /* da igual */ }
      location.href = '/login.html';
    });

    if (titulo) document.title = `${titulo} – CRACUP`;
    return yo;
  }
};
