using System;
using System.Globalization;
using Microsoft.Win32;

namespace ConversorDeArquivos
{
    /// <summary>
    /// Idioma da interface (português ou inglês). Começa pelo idioma do Windows e a escolha
    /// feita no seletor PT/EN fica salva em HKCU\Software\ConversorDeArquivos.
    /// </summary>
    static class L
    {
        const string Key = @"Software\ConversorDeArquivos";
        public static volatile bool En;

        public static string T(string pt, string en)
        {
            return En ? en : pt;
        }

        public static void Load()
        {
            string saved = null;
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Key))
                    if (k != null) saved = k.GetValue("Language") as string;
            }
            catch { }
            if (saved == "en") En = true;
            else if (saved == "pt") En = false;
            else En = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "pt";
        }

        public static void Set(bool english)
        {
            En = english;
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Key))
                    k.SetValue("Language", english ? "en" : "pt");
            }
            catch { }
        }
    }
}
