using System;
using System.Security.Cryptography;
using UnityEngine;

namespace Porchlight.Client.Networking
{
    /// <summary>
    /// Development sign-in: a random token generated once per profile and kept
    /// in PlayerPrefs. Whoever holds the token is that player, so this is only
    /// for local development. It will be replaced by password or Steam sign-in.
    ///
    /// Run a second client as a different player with a different profile,
    /// for example <c>Porchlight.exe -profile sam -name Sam</c>.
    /// </summary>
    public static class DevIdentity
    {
        const string KeyPrefix = "Porchlight.DevToken.";

        /// <summary>The token for a profile, created and saved on first use.</summary>
        public static string Token(string profile)
        {
            var key = KeyPrefix + profile;
            var token = PlayerPrefs.GetString(key, "");
            if (token.Length >= 32) return token;

            var bytes = new byte[32];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(bytes);
            token = BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
            PlayerPrefs.SetString(key, token);
            PlayerPrefs.Save();
            return token;
        }

        /// <summary>Forgets a profile's token, so the next sign-in makes a new player.</summary>
        public static void Forget(string profile)
        {
            PlayerPrefs.DeleteKey(KeyPrefix + profile);
            PlayerPrefs.Save();
        }

        /// <summary>The value after <c>-flag</c> on the command line, or null.</summary>
        public static string CommandLine(string flag)
        {
            var args = Environment.GetCommandLineArgs();
            for (var i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            return null;
        }
    }
}
