using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System;
using System.IO;
using System.Security.Cryptography.X509Certificates;

namespace SobekCM.Startup
{
    /// <summary> Sets up the Data Protection key ring ( which protects the session and sign-in cookies ) </summary>
    /// <remarks> The keys are kept in a stable folder outside the deployed application ( so a redeploy never touches them ),
    /// and protected at rest by, in this order:
    /// <list type="number">
    /// <item> a certificate, when <c>DataProtection:CertificatePath</c> names a .pfx file ( with its password in
    /// <c>DataProtection:CertificatePassword</c> ); this is the way it is done on Linux, and it works on Windows too; </item>
    /// <item> otherwise on Windows, DPAPI at machine scope ( as 5.2 always did ); </item>
    /// <item> otherwise ( Linux without a certificate ) nothing, which is only allowed on a development box: anywhere else
    /// start-up stops with a message, rather than leaving the keys readable on disk. </item>
    /// </list>
    /// <c>DataProtection:KeysFolder</c> moves the keys; by default %ProgramData%\SobekCM\DataProtection-Keys on Windows and
    /// /var/lib/sobekcm/dataprotection-keys elsewhere.  Keys written under one protection can only be read by the same one
    /// ( DPAPI keys can't be read on Linux at all ), so changing it means starting a new key ring: everyone signed in is
    /// signed out once.  Ported from SobekCM 6.0. </remarks>
    public static class DataProtectionStartup
    {
        /// <summary> Application name shared by every process using the same key ring </summary>
        public const string APPLICATION_NAME = "SobekCM";

        /// <summary> Adds Data Protection, with the application name, key folder and protection </summary>
        /// <param name="Services"> The application's services </param>
        /// <param name="Configuration"> The application's configuration ( the DataProtection section ) </param>
        /// <param name="Environment"> The hosting environment ( only a development box may go without protection on Linux ) </param>
        public static void Add(IServiceCollection Services, IConfiguration Configuration, IHostEnvironment Environment)
        {
            IDataProtectionBuilder dataProtection = Services.AddDataProtection()
                .SetApplicationName(APPLICATION_NAME)
                .PersistKeysToFileSystem(new DirectoryInfo(Keys_Folder(Configuration)));

            string certificatePath = Configuration.GetValue<string>("DataProtection:CertificatePath");
            if (!String.IsNullOrWhiteSpace(certificatePath))
            {
                X509Certificate2 certificate = Load_Certificate(certificatePath.Trim(), Configuration.GetValue<string>("DataProtection:CertificatePassword"));
                dataProtection.ProtectKeysWithCertificate(certificate);

                // Read keys with this certificate whether or not it is in the machine's certificate store ( on Linux it
                // never is )
                dataProtection.UnprotectKeysWithAnyCertificate(certificate);
                return;
            }

            if (OperatingSystem.IsWindows())
            {
                dataProtection.ProtectKeysWithDpapi(protectToLocalMachine: true);
                return;
            }

            if (!Environment.IsDevelopment())
            {
                throw new InvalidOperationException("DataProtection:CertificatePath must name a .pfx certificate file ( with " +
                    "DataProtection:CertificatePassword ) to protect the key ring on this operating system.  See LINUX.md.");
            }

            // A development box on Linux or macOS: the keys are left unprotected in the folder ( ASP.NET Core logs a warning )
        }

        /// <summary> The folder holding the keys: DataProtection:KeysFolder, else the standard folder for this
        /// operating system </summary>
        /// <param name="Configuration"> The application's configuration </param>
        /// <returns> Full path of the keys folder </returns>
        public static string Keys_Folder(IConfiguration Configuration)
        {
            string configured = Configuration.GetValue<string>("DataProtection:KeysFolder");
            if (!String.IsNullOrWhiteSpace(configured))
                return configured.Trim();

            if (OperatingSystem.IsWindows())
                return Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.CommonApplicationData), "SobekCM", "DataProtection-Keys");

            return "/var/lib/sobekcm/dataprotection-keys";
        }

        /// <summary> Reads the certificate ( with its private key ) that protects the keys </summary>
        /// <param name="Path_To_File"> The .pfx file </param>
        /// <param name="Password"> Its password, or NULL / empty for none </param>
        /// <returns> The certificate </returns>
        private static X509Certificate2 Load_Certificate(string Path_To_File, string Password)
        {
            if (!File.Exists(Path_To_File))
                throw new InvalidOperationException("DataProtection:CertificatePath '" + Path_To_File + "' does not exist ( or this application can't read it )");

            // The private key is held in memory only, so nothing is written to a user profile or key store ( an IIS
            // application pool identity may have no profile, and Linux has no machine key store )
            X509Certificate2 certificate = X509CertificateLoader.LoadPkcs12FromFile(Path_To_File, String.IsNullOrEmpty(Password) ? null : Password, X509KeyStorageFlags.EphemeralKeySet);
            if (!certificate.HasPrivateKey)
                throw new InvalidOperationException("DataProtection:CertificatePath '" + Path_To_File + "' has no private key; export the certificate with its private key ( .pfx )");

            return certificate;
        }
    }
}
