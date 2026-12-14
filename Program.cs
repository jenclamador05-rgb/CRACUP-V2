using System;
using System.Windows.Forms;

namespace CajaRuralV2
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            ApplicationConfiguration.Initialize();

            string url;
            try
            {
                url = Servidor.Iniciar();          // levanta el servidor local (solo esta computadora)
            }
            catch (Exception ex)
            {
                MessageBox.Show("No se pudo iniciar el sistema:\n\n" + ex.Message, "CRACUP",
                                MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            Application.Run(new Ventana(url));      // muestra la ventana con la pantalla de login
            Servidor.Detener();
        }
    }
}
