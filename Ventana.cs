using System;
using System.IO;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace CajaRuralV2
{
    /// <summary>La única ventana del programa: un navegador (WebView2) que abre el servidor local.</summary>
    public class Ventana : Form
    {
        private readonly WebView2 _web = new WebView2 { Dock = DockStyle.Fill };
        private readonly string _url;

        public Ventana(string url)
        {
            _url = url;
            Text = "CRACUP – Caja Rural (V2)";
            Width = 1200;
            Height = 780;
            MinimumSize = new System.Drawing.Size(900, 600);
            StartPosition = FormStartPosition.CenterScreen;
            Controls.Add(_web);
            Load += async (s, e) => await IniciarAsync();
        }

        private async System.Threading.Tasks.Task IniciarAsync()
        {
            // Los datos del navegador se guardan fuera de la carpeta del proyecto (no se suben a Git)
            string datos = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                        "CajaRuralV2", "WebView2");
            var entorno = await CoreWebView2Environment.CreateAsync(null, datos);
            await _web.EnsureCoreWebView2Async(entorno);

            _web.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            _web.CoreWebView2.Settings.IsStatusBarEnabled = false;
            _web.CoreWebView2.Navigate(_url + "login.html");

            // F5 recarga, F12 abre el inspector (útil para el equipo)
            KeyPreview = true;
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.F5) _web.CoreWebView2.Reload();
                if (e.KeyCode == Keys.F12) _web.CoreWebView2.OpenDevToolsWindow();
            };
        }
    }
}
