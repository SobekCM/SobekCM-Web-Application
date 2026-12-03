using System;

namespace SobekCM.Core.Settings
{
    /// <summary> Local path to the base64-encoded AES-256 key shared with the separate JPEG2000 image
    /// server (SobekCM_ImageServer's own ImageServerOptions.SharedKeyPath, in its appsettings.json --
    /// the two must match byte-for-byte). Set once at startup by SobekCM's RequestContextMiddleware from
    /// its own appsettings.json ("ImageServer:SharedKeyPath"), the same way GcsServiceAccountJsonPathOverride
    /// is read for GCS:ServiceAccountJsonPath. Deliberately kept out of <see cref="Server_Settings"/>: a
    /// secret's location is local machine config, not something that belongs in the shared, DB-backed,
    /// admin-editable instance settings table. </summary>
    public static class ImageServerSharedKey
    {
        /// <summary> Local path to the shared key file, or NULL/empty if not configured ( see <see cref="Resolved_Path"/> ) </summary>
        public static string Path { get; set; }

        /// <summary> Where the key is looked for when "ImageServer:SharedKeyPath" isn't set: C:\SobekCM\Keys on Windows,
        /// /etc/sobekcm/keys elsewhere ( Linux ) </summary>
        public static string Default_Path =>
            OperatingSystem.IsWindows()
                ? @"C:\SobekCM\Keys\image-server-shared-key.txt"
                : "/etc/sobekcm/keys/image-server-shared-key.txt";

        /// <summary> The configured path, else <see cref="Default_Path"/> </summary>
        public static string Resolved_Path => String.IsNullOrWhiteSpace(Path) ? Default_Path : Path.Trim();
    }
}
