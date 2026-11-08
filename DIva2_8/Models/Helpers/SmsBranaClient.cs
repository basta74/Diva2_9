using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace Diva2Web.Models.Helpers
{
    /// <summary>
    /// Prime volani API smsbrana.cz (SMS Connect, HTTP rozhrani).
    /// Nahrazuje PHP branu sms.diva2.cz (connect.php + http.php od smsbrana.cz).
    /// </summary>
    public static class SmsBranaClient
    {
        private const string ApiUrl = "https://api.smsbrana.cz/smsconnect/http.php";

        private const string SaltChars = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789:";

        // jeden HttpClient pro celou aplikaci; brana nesmi drzet pozadavek uzivatele
        private static readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };

        private static readonly TimeZoneInfo pragueZone = FindPragueZone();

        /// <summary>
        /// Testovaci rezim (jen Development, z User Secrets "SmsTest"): SMS jdou z testovaciho uctu
        /// a vsechny na testovaci cislo, zakaznici je nedostanou.
        /// </summary>
        public static SmsTestOptions? Test { get; set; }

        /// <summary>
        /// Odeslani jedne SMS (action=send_sms).
        /// </summary>
        public static SmsBranaResult SendSms(string login, string password, string number, string message)
        {
            if (Test != null)
            {
                login = Test.Login;
                password = Test.Password;
                message = $"TEST pro {number}: {message}";
                number = Test.Number;
            }

            var query = GetAuthData(login, password);
            query["action"] = "send_sms";
            query["number"] = number;
            query["message"] = message;
            query["when"] = "";
            query["sender_id"] = "";
            query["delivery_report"] = "";

            using var request = new HttpRequestMessage(HttpMethod.Get, ApiUrl + "?" + ToQueryString(query));
            using var response = http.Send(request);
            response.EnsureSuccessStatusCode();
            using var reader = new System.IO.StreamReader(response.Content.ReadAsStream(), Encoding.UTF8);

            return SmsBranaResult.Parse(reader.ReadToEnd());
        }

        /// <summary>
        /// Odeslani stejne SMS vice prijemcum najednou (action=xml_queue).
        /// </summary>
        public static async Task<SmsBranaResult> SendQueueAsync(string login, string password, IEnumerable<string> numbers, string message)
        {
            if (Test != null)
            {
                login = Test.Login;
                password = Test.Password;
                message = $"TEST pro {string.Join(", ", numbers)}: {message}";
                numbers = new[] { Test.Number };
            }

            var query = GetAuthData(login, password);
            query["action"] = "xml_queue";

            var queue = new XElement("queue",
                numbers.Select(number => new XElement("sms",
                    new XElement("number", number),
                    new XElement("message", RemoveControlChars(message)),
                    new XElement("when", ""),
                    new XElement("sender_id", ""),
                    new XElement("delivery_report", ""))));
            var xml = new XDocument(new XDeclaration("1.0", "utf-8", null), queue);
            var body = xml.Declaration + xml.ToString(SaveOptions.DisableFormatting);

            // PHP knihovna posilala XML jako cele telo POSTu s timto typem
            using var content = new StringContent(body, Encoding.UTF8, "application/x-www-form-urlencoded");
            using var response = await http.PostAsync(ApiUrl + "?" + ToQueryString(query), content);
            response.EnsureSuccessStatusCode();

            return SmsBranaResult.Parse(await response.Content.ReadAsStringAsync());
        }

        /// <summary>
        /// Prihlaseni pres hash (AUTH_HASH): hash = md5(heslo + cas + salt), heslo se neposila.
        /// </summary>
        private static Dictionary<string, string> GetAuthData(string login, string password)
        {
            if (string.IsNullOrEmpty(login) || string.IsNullOrEmpty(password))
            {
                throw new InvalidOperationException("Neni nastaveno jmeno nebo heslo pro smsbrana.cz");
            }

            var salt = CreateSalt(10);
            var time = TimeZoneInfo.ConvertTime(DateTime.UtcNow, pragueZone).ToString("yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture);

            return new Dictionary<string, string>
            {
                ["login"] = login,
                ["salt"] = salt,
                ["time"] = time,
                ["hash"] = Md5Hex(password + time + salt)
            };
        }

        private static string CreateSalt(int length)
        {
            var result = new StringBuilder(length);
            for (int i = 0; i < length; i++)
            {
                result.Append(SaltChars[RandomNumberGenerator.GetInt32(SaltChars.Length)]);
            }
            return result.ToString();
        }

        private static string Md5Hex(string text)
        {
            var hash = MD5.HashData(Encoding.UTF8.GetBytes(text));
            return Convert.ToHexString(hash).ToLowerInvariant();
        }

        private static string ToQueryString(Dictionary<string, string> values)
        {
            return string.Join("&", values.Select(v => Uri.EscapeDataString(v.Key) + "=" + Uri.EscapeDataString(v.Value ?? "")));
        }

        private static string RemoveControlChars(string text)
        {
            return new string((text ?? "").Where(c => !(c < 0x20 && c != '\t' && c != '\n' && c != '\r')).ToArray());
        }

        private static TimeZoneInfo FindPragueZone()
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById("Europe/Prague");
            }
            catch (TimeZoneNotFoundException)
            {
                return TimeZoneInfo.FindSystemTimeZoneById("Central Europe Standard Time");
            }
        }
    }

    public class SmsTestOptions
    {
        public string Login { get; set; } = "";

        public string Password { get; set; } = "";

        /// <summary>
        /// cislo, na ktere jdou vsechny SMS
        /// </summary>
        public string Number { get; set; } = "";
    }

    /// <summary>
    /// Odpoved API:&lt;result&gt;&lt;err&gt;0&lt;/err&gt;&lt;price/&gt;&lt;sms_count/&gt;&lt;credit/&gt;&lt;sms_id/&gt;&lt;/result&gt;
    /// </summary>
    public class SmsBranaResult
    {
        /// <summary>
        /// 0 = odeslano, jinak kod chyby smsbrana.cz (napr. 2 = spatne prihlaseni)
        /// </summary>
        public int Err { get; set; } = -1;

        public double Credit { get; set; } = -1;

        public double Price { get; set; }

        public int SmsCount { get; set; }

        public string? SmsId { get; set; }

        /// <summary>
        /// cela odpoved brany - uklada se do logu
        /// </summary>
        public string Raw { get; set; } = "";

        public static SmsBranaResult Parse(string raw)
        {
            var result = new SmsBranaResult { Raw = raw };

            var xmlStart = raw.IndexOf('<');
            if (xmlStart < 0)
            {
                throw new InvalidOperationException("smsbrana.cz nevratila XML: " + (raw.Length > 300 ? raw.Substring(0, 300) : raw));
            }

            var xml = XElement.Parse(raw.Substring(xmlStart));

            if (int.TryParse(xml.Element("err")?.Value, out int err))
            {
                result.Err = err;
            }
            if (double.TryParse(xml.Element("credit")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double credit))
            {
                result.Credit = credit;
            }
            if (double.TryParse(xml.Element("price")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double price))
            {
                result.Price = price;
            }
            if (int.TryParse(xml.Element("sms_count")?.Value, out int count))
            {
                result.SmsCount = count;
            }
            result.SmsId = xml.Element("sms_id")?.Value;

            return result;
        }
    }
}
