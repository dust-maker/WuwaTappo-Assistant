using System;
using System.Drawing;
using System.Windows.Forms;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
namespace TappoChest
{
    // Draw the actual controls with a fictional install path for the guide.
    internal static class Preview
    {
        [DllImport("user32.dll")]static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
        [STAThread] static int Main(string[] args)
        {
            SetProcessDpiAwarenessContext(new IntPtr(-4));
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using(var form=new ConnectForm(false,false,true)){
                form.ShowInTaskbar=false;
                form.StartPosition=FormStartPosition.Manual;
                form.Location=new Point(-18000,-18000);
                form.Show();
                Application.DoEvents();
                if(form.Hotkey.Checked || form.Login.Checked) return 1;
                form.Hotkey.Checked=true;
                if(!form.Hotkey.Checked) return 2;
                using(var image=new Bitmap(form.Width,form.Height)){
                    form.DrawToBitmap(image,new Rectangle(0,0,form.Width,form.Height));
                    using(var client=image.Clone(new Rectangle((form.Width-form.ClientSize.Width)/2,form.Height-form.ClientSize.Height-(form.Width-form.ClientSize.Width)/2,form.ClientSize.Width,form.ClientSize.Height),image.PixelFormat)){
                        client.Save(args[0],ImageFormat.Png);
                    }
                }
            }
            Console.WriteLine("PASS form preview + optional modes");
            return 0;
        }
    }
}
