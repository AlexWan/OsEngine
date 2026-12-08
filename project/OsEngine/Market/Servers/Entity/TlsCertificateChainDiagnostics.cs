/*
 *Your rights to use the code are governed by this license https://github.com/AlexWan/OsEngine/blob/master/LICENSE
 *Ваши права на использование кода регулируются данной лицензией http://o-s-a.net/doc/license_simple_engine.pdf
*/

using System;
using System.Collections.Generic;
using System.Net;
using System.Reflection;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;

using OsEngine.Language;

namespace OsEngine.Market.Servers.Entity
{
    /// <summary>
    /// Диагностика разрыва цепочки TLS-сертификатов (FEATURE-0145): детект цепочечной ошибки,
    /// классификация по хранилищам Root/CA/Disallowed, человекочитаемое сообщение и машинострока
    /// фиксированного формата. Гарантия F1: публичные методы никогда не бросают — они вызываются
    /// из async void PrimeThreadArea и catch-блоков коннекторов, где исключение убило бы реконнект-луп.
    /// Только чтение хранилищ, автоправок нет.
    /// </summary>
    public static class TlsCertificateChainDiagnostics
    {
        public const string MachineTag = "TLS_CERT_DIAG";
        public const string CodeUntrustedRoot = "CERT_CHAIN_UNTRUSTED_ROOT";
        public const string CodeRootMissing = "CERT_ROOT_MISSING";
        public const string CodeStoreDisallowed = "CERT_STORE_DISALLOWED";

        // F2: gRPC доносит TLS-ошибку через цепочку обёрток; обход с потолком, чтобы
        // цикл InnerException на аномальной цепи не подвесил error-path.
        private const int InnerChainDepthLimit = 10;

        private const string FixCodes =
            "REMOVE_FROM_DISALLOWED,IMPORT_ROOT_TO_TRUSTED,IMPORT_SUB_TO_INTERMEDIATE,RESTART_TERMINAL";

        private static readonly string[] NuCsChainNames = new string[] { "Russian Trusted Root CA", "Russian Trusted Sub CA" };
        private static readonly string[] NuCsRootNames = new string[] { "Russian Trusted Root CA" };

        private const string HostPattern = "^[a-z0-9.\\-]+$";
        private static readonly Regex HostRegex = new Regex(HostPattern, RegexOptions.Compiled);

        private static string[] _embeddedNuCsThumbprints;
        private static readonly object _thumbprintsLocker = new object();

        // V1 (ревью ОДТФ): при инжектированном storeReader (офлайн-тест) реальное Disallowed
        // не открывается для дозаполнения полей — иначе машинострока зависит от хранилищ машины теста.
        [ThreadStatic] private static bool _storeReaderInjected;

        // V2 (ревью ОДТФ, до 6 ReadOnly-открытий на секвенированный вызов): классификация по
        // реальному пути запоминает совпавший сертификат Disallowed, машинострока берёт поля
        // из кэша и заново хранилище не открывает.
        [ThreadStatic] private static string _disallowedCertField;
        [ThreadStatic] private static string _disallowedThumbField;

        /// <summary>Цепочечная ли это ошибка TLS: тип AuthenticationException первичен, текстовые признаки — дополнение.</summary>
        public static bool IsCertificateChainFailure(Exception error)
        {
            try
            {
                if (error == null)
                {
                    return false;
                }

                Exception current = error;
                for (int depth = 1; current != null && depth <= InnerChainDepthLimit; depth++)
                {
                    if (current is AuthenticationException)
                    {
                        return true;
                    }

                    string message = current.Message;
                    if (message != null)
                    {
                        string lowered = message.ToLowerInvariant();
                        if (lowered.Contains("remotecertificatechainerrors")
                            || lowered.Contains("the certificate chain"))
                        {
                            return true;
                        }
                    }

                    current = current.InnerException;
                }
            }
            catch
            {
                // F1 never-throw: диагностика не имеет права стать новой причиной падения
            }

            return false;
        }

        /// <summary>
        /// Классификация по первому совпадению: корень/суб CA НУЦ в Disallowed → CERT_STORE_DISALLOWED;
        /// нет корня НУЦ в Root/CA → CERT_ROOT_MISSING; иначе CERT_CHAIN_UNTRUSTED_ROOT.
        /// storeReader — точка инжекции для офлайн-теста, null = реальные X509Store (только чтение).
        /// </summary>
        public static string ClassifyChainFailure(Func<StoreName, StoreLocation, List<X509Certificate2>> storeReader)
        {
            try
            {
                _storeReaderInjected = storeReader != null;
                _disallowedCertField = null;
                _disallowedThumbField = null;

                Func<StoreName, StoreLocation, List<X509Certificate2>> reader = storeReader ?? ReadStoreCertificates;

                StoreLocation[] locations = new StoreLocation[] { StoreLocation.LocalMachine, StoreLocation.CurrentUser };

                foreach (StoreLocation location in locations)
                {
                    List<X509Certificate2> disallowed = ReadOrEmpty(reader, StoreName.Disallowed, location);
                    foreach (X509Certificate2 certificate in disallowed)
                    {
                        if (CertificateMatchesNuCs(certificate, false))
                        {
                            if (storeReader == null)
                            {
                                _disallowedCertField = SanitizeToken(certificate.Subject);
                                _disallowedThumbField = NormalizeThumbprint(certificate.Thumbprint);
                            }
                            return CodeStoreDisallowed;
                        }
                    }
                }

                bool rootPresent = false;
                StoreName[] trustedStores = new StoreName[] { StoreName.Root, StoreName.CertificateAuthority };
                foreach (StoreName storeName in trustedStores)
                {
                    foreach (StoreLocation location in locations)
                    {
                        List<X509Certificate2> certificates = ReadOrEmpty(reader, storeName, location);
                        foreach (X509Certificate2 certificate in certificates)
                        {
                            if (CertificateMatchesNuCs(certificate, true))
                            {
                                rootPresent = true;
                            }
                        }
                    }
                }

                if (!rootPresent)
                {
                    return CodeRootMissing;
                }

                return CodeUntrustedRoot;
            }
            catch
            {
                // F1: провал чтения хранилищ — общий код с пустыми полями, без исключения
                return CodeUntrustedRoot;
            }
        }

        /// <summary>
        /// Машинострока фиксированного формата, ровно одна физическая строка (F4):
        /// TLS_CERT_DIAG|v=1|code=…|cert=…|store=…|thumb=…|host=…|fix=… .
        /// Пустые поля печатаются как "-", IP-литерал в host заменяется на "-", store вне
        /// закрытого набора выводится из кода. Для CERT_STORE_DISALLOWED без полей поля
        /// берутся из совпадения последней классификации (кэш, без повторного открытия
        /// хранилищ — V1/V2 ревью ОДТФ); при инжектированном классификаторе дозаполнение
        /// реальным Disallowed пропускается; вне секвенированного вызова — единичное
        /// ReadOnly-чтение, never-throw.
        /// </summary>
        public static string BuildMachineLine(string code, string certSubject, string store, string thumbprintHex, string host)
        {
            try
            {
                string codeOut = code == CodeStoreDisallowed || code == CodeRootMissing ? code : CodeUntrustedRoot;
                string certOut = SanitizeToken(certSubject);
                string thumbOut = NormalizeThumbprint(thumbprintHex);

                if (codeOut == CodeStoreDisallowed && certOut == "-" && thumbOut == "-")
                {
                    if (_storeReaderInjected)
                    {
                        // V1: офлайн-классификация не должна протекать в реальное хранилище машины
                    }
                    else if (_disallowedCertField != null)
                    {
                        certOut = _disallowedCertField;
                        thumbOut = _disallowedThumbField == null ? "-" : _disallowedThumbField;
                    }
                    else
                    {
                        FillDisallowedFieldsFromStore(out certOut, out thumbOut);
                    }
                }

                string storeOut = NormalizeStoreField(store, codeOut);
                string hostOut = NormalizeHost(host);

                StringBuilder line = new StringBuilder(160);
                line.Append(MachineTag);
                line.Append("|v=1");
                line.Append("|code=").Append(codeOut);
                line.Append("|cert=").Append(certOut);
                line.Append("|store=").Append(storeOut);
                line.Append("|thumb=").Append(thumbOut);
                line.Append("|host=").Append(hostOut);
                line.Append("|fix=").Append(FixCodes);
                return line.ToString();
            }
            catch
            {
                // F1: даже отказ сборки строки даёт валидную машиностроку с пустыми полями
                return MachineTag + "|v=1|code=" + CodeUntrustedRoot + "|cert=-|store=NONE|thumb=-|host=-|fix=" + FixCodes;
            }
        }

        /// <summary>
        /// Текст отдельной человекочитаемой записи лога с пошаговым исправлением; null, если
        /// ошибка не цепочечная (запись тогда не добавляется). Машинострока инструкцию не дублирует (F4).
        /// </summary>
        public static string BuildHumanMessage(Exception error, string host)
        {
            try
            {
                if (!IsCertificateChainFailure(error))
                {
                    return null;
                }

                string text = OsLocalization.Market.Message114;
                string hostOut = NormalizeHost(host);
                if (hostOut != "-")
                {
                    text = text + " host=" + hostOut;
                }
                return text;
            }
            catch
            {
                // F1 never-throw
                return null;
            }
        }

        // ---- private ----

        private static List<X509Certificate2> ReadOrEmpty(
            Func<StoreName, StoreLocation, List<X509Certificate2>> reader, StoreName name, StoreLocation location)
        {
            List<X509Certificate2> certificates = reader(name, location);
            return certificates ?? new List<X509Certificate2>();
        }

        private static bool CertificateMatchesNuCs(X509Certificate2 certificate, bool rootOnly)
        {
            string[] names = rootOnly ? NuCsRootNames : NuCsChainNames;
            foreach (string name in names)
            {
                if (certificate.Subject != null && certificate.Subject.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            if (!rootOnly)
            {
                string thumbprint = certificate.Thumbprint;
                if (thumbprint != null)
                {
                    foreach (string embedded in GetEmbeddedNuCsThumbprints())
                    {
                        if (string.Equals(thumbprint, embedded, StringComparison.OrdinalIgnoreCase))
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        private static string[] GetEmbeddedNuCsThumbprints()
        {
            lock (_thumbprintsLocker)
            {
                if (_embeddedNuCsThumbprints != null)
                {
                    return _embeddedNuCsThumbprints;
                }

                List<string> thumbprints = new List<string>();
                try
                {
                    Assembly assembly = typeof(TlsCertificateChainDiagnostics).Assembly;
                    foreach (string resourceName in assembly.GetManifestResourceNames())
                    {
                        if (resourceName.EndsWith("russian_trusted_root_ca.cer", StringComparison.OrdinalIgnoreCase)
                            || resourceName.EndsWith("russian_trusted_sub_ca.cer", StringComparison.OrdinalIgnoreCase))
                        {
                            try
                            {
                                using (System.IO.Stream stream = assembly.GetManifestResourceStream(resourceName))
                                {
                                    if (stream != null)
                                    {
                                        byte[] data = new byte[stream.Length];
                                        int offset = 0;
                                        while (offset < data.Length)
                                        {
                                            int read = stream.Read(data, offset, data.Length - offset);
                                            if (read <= 0)
                                            {
                                                break;
                                            }
                                            offset += read;
                                        }

                                        if (offset == data.Length && data.Length > 0)
                                        {
                                            using (X509Certificate2 certificate = new X509Certificate2(data))
                                            {
                                                thumbprints.Add(certificate.Thumbprint);
                                            }
                                        }
                                    }
                                }
                            }
                            catch
                            {
                                // отдельный битый ресурс не должен гасить диагностику целиком
                            }
                        }
                    }
                }
                catch
                {
                    // F1: без embedded-корней матчинг идёт по subject
                }

                _embeddedNuCsThumbprints = thumbprints.ToArray();
                return _embeddedNuCsThumbprints;
            }
        }

        private static List<X509Certificate2> ReadStoreCertificates(StoreName name, StoreLocation location)
        {
            // V2 (ревью ОДТФ): недоступное хранилище не проглатывается в пустой список — иначе
            // отказ чтения выдаётся классификатором как «корня нет» (CERT_ROOT_MISSING). Бросок
            // уходит в catch-all ClassifyChainFailure: отказоустойчивый код CERT_CHAIN_UNTRUSTED_ROOT.
            List<X509Certificate2> result = new List<X509Certificate2>();
            using (X509Store store = new X509Store(name, location))
            {
                store.Open(OpenFlags.ReadOnly);
                foreach (X509Certificate2 certificate in store.Certificates)
                {
                    result.Add(certificate);
                }
            }
            return result;
        }

        private static void FillDisallowedFieldsFromStore(out string certOut, out string thumbOut)
        {
            certOut = "-";
            thumbOut = "-";
            try
            {
                StoreLocation[] locations = new StoreLocation[] { StoreLocation.LocalMachine, StoreLocation.CurrentUser };
                foreach (StoreLocation location in locations)
                {
                    foreach (X509Certificate2 certificate in ReadStoreCertificates(StoreName.Disallowed, location))
                    {
                        if (CertificateMatchesNuCs(certificate, false))
                        {
                            certOut = SanitizeToken(certificate.Subject);
                            thumbOut = NormalizeThumbprint(certificate.Thumbprint);
                            return;
                        }
                    }
                }
            }
            catch
            {
                // F1 never-throw
            }
        }

        private static string NormalizeStoreField(string store, string codeOut)
        {
            string upper = store == null ? "" : store.Trim().ToUpperInvariant();
            if (upper == "DISALLOWED" || upper == "ROOT" || upper == "CA" || upper == "NONE")
            {
                return upper;
            }
            return codeOut == CodeStoreDisallowed ? "DISALLOWED" : "NONE";
        }

        private static string NormalizeThumbprint(string thumbprintHex)
        {
            if (string.IsNullOrWhiteSpace(thumbprintHex) || thumbprintHex.Trim() == "-")
            {
                return "-";
            }

            string upper = thumbprintHex.Trim().ToUpperInvariant();
            if (upper.Length == 40)
            {
                bool hex = true;
                foreach (char symbol in upper)
                {
                    if (!((symbol >= '0' && symbol <= '9') || (symbol >= 'A' && symbol <= 'F')))
                    {
                        hex = false;
                        break;
                    }
                }
                if (hex)
                {
                    return upper;
                }
            }

            return "-";
        }

        private static string NormalizeHost(string host)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(host) || host.Trim() == "-")
                {
                    return "-";
                }

                string value = host.Trim();

                if (value.Contains("://"))
                {
                    Uri uri;
                    if (Uri.TryCreate(value, UriKind.Absolute, out uri) && uri.Host.Length > 0)
                    {
                        value = uri.Host;
                    }
                }
                else
                {
                    int portSeparator = value.LastIndexOf(':');
                    if (portSeparator > 0 && portSeparator < value.Length - 1)
                    {
                        string port = value.Substring(portSeparator + 1);
                        bool allDigits = true;
                        foreach (char symbol in port)
                        {
                            if (symbol < '0' || symbol > '9')
                            {
                                allDigits = false;
                                break;
                            }
                        }
                        if (allDigits)
                        {
                            value = value.Substring(0, portSeparator);
                        }
                    }
                }

                IPAddress parsed;
                if (IPAddress.TryParse(value, out parsed))
                {
                    return "-";
                }

                value = value.ToLowerInvariant();
                if (HostRegex.IsMatch(value))
                {
                    return value;
                }
            }
            catch
            {
                // F1 never-throw
            }

            return "-";
        }

        private static string SanitizeToken(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return "-";
            }

            StringBuilder token = new StringBuilder(raw.Length);
            foreach (char symbol in raw)
            {
                if (symbol == ' ' || symbol == '\t' || symbol == '\r' || symbol == '\n'
                    || symbol == '|' || symbol == ',' || symbol == ':' || symbol == ';')
                {
                    token.Append('+');
                }
                else
                {
                    token.Append(symbol);
                }

                if (token.Length >= 200)
                {
                    break;
                }
            }

            string result = token.ToString();
            return result.Length == 0 ? "-" : result;
        }
    }
}
