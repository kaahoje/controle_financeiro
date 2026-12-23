using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;

namespace GestorContas.Web.Services.Seguranca
{
    public interface IDoisFatoresService
    {
        string GerarSegredoTotpBase32();
        string GerarUriGoogleAuthenticator(string segredoBase32, string conta = "Admin", string emissor = "GestorContas");
        bool ValidarCodigoTotp(string segredoBase32, string codigo);
        string GerarSenhaMestraForte(int tamanho = 15);
        (string Hash, string Algoritmo) GerarHashPosQuantico(string senha);
        bool ValidarHashPosQuantico(string senha, string hashArmazenado);
        string ProtegerSegredo(string segredoPlano);
        string DesprotegerSegredo(string segredoProtegido);
    }

    public class DoisFatoresService : IDoisFatoresService
    {
        private const string Base32Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        private const int Pbkdf2Iterations = 600_000;
        private const int SaltBytes = 32;
        private const int HashBytes = 64;

        private readonly IDataProtector _protector;

        public DoisFatoresService(IDataProtectionProvider dataProtectionProvider)
        {
            _protector = dataProtectionProvider.CreateProtector("GestorContas.Seguranca2FA.TotpSecret.v1");
        }

        public string GerarSegredoTotpBase32()
        {
            var bytes = RandomNumberGenerator.GetBytes(20); // 160-bit RFC 4226/6238 secret
            return ToBase32(bytes);
        }

        public string GerarUriGoogleAuthenticator(string segredoBase32, string conta = "Admin", string emissor = "GestorContas")
        {
            var label = Uri.EscapeDataString($"{emissor}:{conta}");
            var issuer = Uri.EscapeDataString(emissor);
            return $"otpauth://totp/{label}?secret={segredoBase32}&issuer={issuer}&algorithm=SHA1&digits=6&period=30";
        }

        public bool ValidarCodigoTotp(string segredoBase32, string codigo)
        {
            if (string.IsNullOrWhiteSpace(segredoBase32) || string.IsNullOrWhiteSpace(codigo))
                return false;

            var limpo = new string(codigo.Where(char.IsDigit).ToArray());
            if (limpo.Length != 6)
                return false;

            byte[] key;
            try
            {
                key = FromBase32(segredoBase32);
            }
            catch
            {
                return false;
            }

            var unixSeconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var currentStep = unixSeconds / 30;

            // Tolerância de ±1 janela (30s) para pequenos desvios de relógio
            for (long offset = -1; offset <= 1; offset++)
            {
                var esperado = ComputeTotp(key, currentStep + offset);
                if (CryptographicOperations.FixedTimeEquals(
                        Encoding.UTF8.GetBytes(esperado),
                        Encoding.UTF8.GetBytes(limpo)))
                {
                    return true;
                }
            }

            return false;
        }

        public string GerarSenhaMestraForte(int tamanho = 15)
        {
            if (tamanho < 15) tamanho = 15;

            const string maiusculas = "ABCDEFGHJKLMNPQRSTUVWXYZ";
            const string minusculas = "abcdefghijkmnopqrstuvwxyz";
            const string digitos = "23456789";
            const string simbolos = "!@#$%&*?-_=+";
            const string todos = maiusculas + minusculas + digitos + simbolos;

            var chars = new char[tamanho];
            var idx = 0;

            // Garante diversidade mínima de classes de caracteres
            for (int i = 0; i < 3; i++) chars[idx++] = maiusculas[RandomNumberGenerator.GetInt32(maiusculas.Length)];
            for (int i = 0; i < 3; i++) chars[idx++] = minusculas[RandomNumberGenerator.GetInt32(minusculas.Length)];
            for (int i = 0; i < 3; i++) chars[idx++] = digitos[RandomNumberGenerator.GetInt32(digitos.Length)];
            for (int i = 0; i < 3; i++) chars[idx++] = simbolos[RandomNumberGenerator.GetInt32(simbolos.Length)];

            while (idx < tamanho)
            {
                chars[idx++] = todos[RandomNumberGenerator.GetInt32(todos.Length)];
            }

            // Embaralhamento criptográfico Fisher-Yates
            for (int i = chars.Length - 1; i > 0; i--)
            {
                int j = RandomNumberGenerator.GetInt32(i + 1);
                (chars[i], chars[j]) = (chars[j], chars[i]);
            }

            return new string(chars);
        }

        public (string Hash, string Algoritmo) GerarHashPosQuantico(string senha)
        {
            var salt = RandomNumberGenerator.GetBytes(SaltBytes);
            var usaSha3 = SHA3_512.IsSupported;
            var preHash = PreHashPosQuantico(senha, salt, usaSha3);
            var derived = Rfc2898DeriveBytes.Pbkdf2(preHash, salt, Pbkdf2Iterations, HashAlgorithmName.SHA512, HashBytes);

            var prefixo = usaSha3 ? "PQC-SHA3_512-PBKDF2_SHA512" : "PQC-SHA512-PBKDF2_SHA512";
            var algoritmo = usaSha3
                ? $"SHA3-512 + PBKDF2-HMAC-SHA512 ({Pbkdf2Iterations} iter, 512-bit)"
                : $"SHA-512 + PBKDF2-HMAC-SHA512 ({Pbkdf2Iterations} iter, 512-bit)";

            var formato = $"{prefixo}${Pbkdf2Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(derived)}";
            return (formato, algoritmo);
        }

        public bool ValidarHashPosQuantico(string senha, string hashArmazenado)
        {
            if (string.IsNullOrWhiteSpace(senha) || string.IsNullOrWhiteSpace(hashArmazenado))
                return false;

            var partes = hashArmazenado.Split('$');
            if (partes.Length != 4)
                return false;

            var prefixo = partes[0];
            if (!int.TryParse(partes[1], out var iteracoes) || iteracoes <= 0)
                return false;

            byte[] salt;
            byte[] hashEsperado;
            try
            {
                salt = Convert.FromBase64String(partes[2]);
                hashEsperado = Convert.FromBase64String(partes[3]);
            }
            catch
            {
                return false;
            }

            var usaSha3 = prefixo == "PQC-SHA3_512-PBKDF2_SHA512";
            if (usaSha3 && !SHA3_512.IsSupported)
                return false;

            var preHash = PreHashPosQuantico(senha, salt, usaSha3);
            var hashCalculado = Rfc2898DeriveBytes.Pbkdf2(preHash, salt, iteracoes, HashAlgorithmName.SHA512, hashEsperado.Length);

            return CryptographicOperations.FixedTimeEquals(hashCalculado, hashEsperado);
        }

        public string ProtegerSegredo(string segredoPlano) => _protector.Protect(segredoPlano);

        public string DesprotegerSegredo(string segredoProtegido) => _protector.Unprotect(segredoProtegido);

        private static byte[] PreHashPosQuantico(string senha, byte[] salt, bool usaSha3)
        {
            var senhaBytes = Encoding.UTF8.GetBytes(senha);
            var combinado = new byte[salt.Length + senhaBytes.Length];
            Buffer.BlockCopy(salt, 0, combinado, 0, salt.Length);
            Buffer.BlockCopy(senhaBytes, 0, combinado, salt.Length, senhaBytes.Length);

            return usaSha3 ? SHA3_512.HashData(combinado) : SHA512.HashData(combinado);
        }

        private static string ComputeTotp(byte[] key, long timestep)
        {
            var counter = BitConverter.GetBytes(timestep);
            if (BitConverter.IsLittleEndian)
                Array.Reverse(counter);

            using var hmac = new HMACSHA1(key);
            var hash = hmac.ComputeHash(counter);
            int offset = hash[^1] & 0x0F;

            int binary =
                ((hash[offset] & 0x7F) << 24) |
                ((hash[offset + 1] & 0xFF) << 16) |
                ((hash[offset + 2] & 0xFF) << 8) |
                (hash[offset + 3] & 0xFF);

            int otp = binary % 1_000_000;
            return otp.ToString("D6");
        }

        private static string ToBase32(byte[] data)
        {
            var sb = new StringBuilder((data.Length * 8 + 4) / 5);
            int buffer = data[0];
            int next = 1;
            int bitsLeft = 8;

            while (bitsLeft > 0 || next < data.Length)
            {
                if (bitsLeft < 5)
                {
                    if (next < data.Length)
                    {
                        buffer <<= 8;
                        buffer |= data[next++] & 0xFF;
                        bitsLeft += 8;
                    }
                    else
                    {
                        int pad = 5 - bitsLeft;
                        buffer <<= pad;
                        bitsLeft += pad;
                    }
                }

                int index = 0x1F & (buffer >> (bitsLeft - 5));
                bitsLeft -= 5;
                sb.Append(Base32Alphabet[index]);
            }

            return sb.ToString();
        }

        private static byte[] FromBase32(string base32)
        {
            var cleaned = base32.Trim().Replace(" ", "").Replace("-", "").ToUpperInvariant();
            var bytes = new List<byte>(cleaned.Length * 5 / 8);
            int buffer = 0;
            int bitsLeft = 0;

            foreach (char c in cleaned)
            {
                if (c == '=') break;
                int val = Base32Alphabet.IndexOf(c);
                if (val < 0) throw new FormatException("Caractere Base32 inválido.");

                buffer <<= 5;
                buffer |= val & 0x1F;
                bitsLeft += 5;

                if (bitsLeft >= 8)
                {
                    bytes.Add((byte)(buffer >> (bitsLeft - 8)));
                    bitsLeft -= 8;
                }
            }

            return bytes.ToArray();
        }
    }
}
