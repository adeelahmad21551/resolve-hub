using System;
using System.Security.Cryptography;

namespace ResolveHub.Core.Security
{

    public static class SecureHasher
    {

        private const int SaltBytes       = 16;
        private const int HashBytes       = 32;
        private const int Iterations      = 100_000;
        private const char Delimiter      = ':';

        public static string Hash(string plainPassword)
        {
            if (string.IsNullOrWhiteSpace(plainPassword))
                throw new ArgumentException("Password cannot be null or empty.", nameof(plainPassword));

            byte[] salt = RandomNumberGenerator.GetBytes(SaltBytes);

            byte[] hash = DeriveKey(plainPassword, salt);

            return $"{Convert.ToBase64String(salt)}{Delimiter}{Convert.ToBase64String(hash)}";
        }

        public static bool Verify(string plainPassword, string storedHash)
        {
            if (string.IsNullOrWhiteSpace(plainPassword) || string.IsNullOrWhiteSpace(storedHash))
                return false;

            try
            {

                string[] parts = storedHash.Split(Delimiter);
                if (parts.Length != 2)
                    return false;

                byte[] salt         = Convert.FromBase64String(parts[0]);
                byte[] expectedHash = Convert.FromBase64String(parts[1]);

                byte[] actualHash = DeriveKey(plainPassword, salt);

                return CryptographicOperations.FixedTimeEquals(actualHash, expectedHash);
            }
            catch
            {

                return false;
            }
        }

        private static byte[] DeriveKey(string password, byte[] salt)
        {
            return Rfc2898DeriveBytes.Pbkdf2(
                password:       password,
                salt:           salt,
                iterations:     Iterations,
                hashAlgorithm:  HashAlgorithmName.SHA256,
                outputLength:   HashBytes);
        }
    }
}
