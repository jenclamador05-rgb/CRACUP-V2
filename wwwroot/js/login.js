const form    = document.getElementById('form-login');
const usuario = document.getElementById('usuario');
const clave   = document.getElementById('clave');
const boton   = document.getElementById('btn-ingresar');
const mensaje = document.getElementById('mensaje');

// Recuerda el último rol usado en este equipo (solo comodidad)
try {
  const ultimo = localStorage.getItem('ultimoRol');
  const radio = ultimo && form.querySelector(`input[name="rol"][value="${ultimo}"]`);
  if (radio) radio.checked = true;
} catch (e) { /* sin almacenamiento: no pasa nada */ }

document.getElementById('ver-clave').addEventListener('click', () => {
  clave.type = clave.type === 'password' ? 'text' : 'password';
});

function marcar(nombre, falta) {
  form.querySelector(`[data-para="${nombre}"]`).classList.toggle('visible', falta);
}

// El aviso "Requerido" se quita en cuanto la persona completa el campo
form.addEventListener('input', () => {
  const rol = form.querySelector('input[name="rol"]:checked');
  marcar('rol', !rol && form.querySelector('[data-para="rol"]').classList.contains('visible'));
  if (usuario.value.trim() !== '') marcar('usuario', false);
  if (clave.value !== '') marcar('clave', false);
});

form.addEventListener('submit', async e => {
  e.preventDefault();
  mensaje.textContent = '';

  const rol = (form.querySelector('input[name="rol"]:checked') || {}).value || '';
  const faltaRol = rol === '', faltaUsuario = usuario.value.trim() === '', faltaClave = clave.value === '';
  marcar('rol', faltaRol); marcar('usuario', faltaUsuario); marcar('clave', faltaClave);
  if (faltaRol || faltaUsuario || faltaClave) return;

  boton.disabled = true;
  try {
    await Api.post('sistema/login', { usuario: usuario.value.trim(), clave: clave.value, rol });
    try { localStorage.setItem('ultimoRol', rol); } catch (e) { /* da igual */ }
    location.href = '/inicio.html';
  } catch (err) {
    mensaje.textContent = err.message;
    clave.value = '';
    clave.focus();
  } finally {
    boton.disabled = false;
  }
});

usuario.focus();
