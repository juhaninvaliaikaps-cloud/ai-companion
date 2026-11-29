using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace AICompanion.Core
{
    public struct RoomGeo
    {
        public double Latitude;
        public double Longitude;

        public RoomGeo(double latitude, double longitude)
        {
            Latitude = latitude;
            Longitude = longitude;
        }
    }

    /// <summary>
    /// JUH-262: an offline latitude/longitude for the room's daylight. The automatic path reads
    /// the Windows region's country and looks it up here; no location service, IP lookup or
    /// network call is used. A manual setting overrides the latitude.
    /// </summary>
    public static class RoomLatitude
    {
        public const string Automatic = "auto";
        public const string Manual = "manual";
        public const double DefaultLatitude = 60.17;
        public const double DefaultLongitude = 24.94;

        static readonly Dictionary<string, RoomGeo> Countries =
            new Dictionary<string, RoomGeo>(StringComparer.OrdinalIgnoreCase)
            {
                { "FI", new RoomGeo(60.17, 24.94) },
                { "SE", new RoomGeo(59.33, 18.07) },
                { "NO", new RoomGeo(59.91, 10.75) },
                { "DK", new RoomGeo(55.68, 12.57) },
                { "IS", new RoomGeo(64.15, -21.94) },
                { "EE", new RoomGeo(59.44, 24.75) },
                { "LV", new RoomGeo(56.95, 24.11) },
                { "LT", new RoomGeo(54.69, 25.28) },
                { "RU", new RoomGeo(55.75, 37.62) },
                { "PL", new RoomGeo(52.23, 21.01) },
                { "DE", new RoomGeo(52.52, 13.40) },
                { "NL", new RoomGeo(52.37, 4.90) },
                { "BE", new RoomGeo(50.85, 4.35) },
                { "FR", new RoomGeo(48.86, 2.35) },
                { "ES", new RoomGeo(40.42, -3.70) },
                { "PT", new RoomGeo(38.72, -9.14) },
                { "IT", new RoomGeo(41.90, 12.50) },
                { "AT", new RoomGeo(48.21, 16.37) },
                { "CH", new RoomGeo(46.95, 7.45) },
                { "CZ", new RoomGeo(50.08, 14.44) },
                { "GR", new RoomGeo(37.98, 23.73) },
                { "TR", new RoomGeo(39.93, 32.86) },
                { "GB", new RoomGeo(51.51, -0.13) },
                { "IE", new RoomGeo(53.35, -6.26) },
                { "US", new RoomGeo(39.83, -98.58) },
                { "CA", new RoomGeo(56.13, -106.35) },
                { "MX", new RoomGeo(23.63, -102.55) },
                { "BR", new RoomGeo(-15.79, -47.88) },
                { "AR", new RoomGeo(-34.60, -58.38) },
                { "CL", new RoomGeo(-33.45, -70.67) },
                { "ZA", new RoomGeo(-26.20, 28.05) },
                { "EG", new RoomGeo(30.04, 31.24) },
                { "IN", new RoomGeo(28.61, 77.21) },
                { "CN", new RoomGeo(39.90, 116.40) },
                { "JP", new RoomGeo(35.68, 139.69) },
                { "KR", new RoomGeo(37.57, 126.98) },
                { "SG", new RoomGeo(1.35, 103.82) },
                { "AU", new RoomGeo(-33.87, 151.21) },
                { "NZ", new RoomGeo(-41.29, 174.78) },
            };

        /// <summary>The current Windows region's country, or null when it cannot be read.</summary>
        public static string CurrentCountry()
        {
            string geographic = null;
            try
            {
                geographic = WindowsGeoCountry();
            }
            catch (Exception)
            {
            }

            string culture = null;
            try
            {
                culture = RegionInfo.CurrentRegion.TwoLetterISORegionName;
            }
            catch (Exception)
            {
            }

            return CountryFromSources(geographic, culture);
        }

        /// <summary>
        /// Prefer the Windows geographic home over the display/format culture. Unity can report
        /// en-US as the culture while the user's home country is Finland; the region setting is
        /// the geographic source. Visible for the locale regression test.
        /// </summary>
        public static string CountryFromSources(string geographicHome, string cultureCountry)
        {
            var home = NormalizeCountry(geographicHome);
            if (home.Length > 0 && Countries.ContainsKey(home))
                return home;
            var culture = NormalizeCountry(cultureCountry);
            return culture.Length > 0 && Countries.ContainsKey(culture) ? culture : null;
        }

        static string NormalizeCountry(string code)
        {
            return string.IsNullOrWhiteSpace(code) ? string.Empty : code.Trim().ToUpperInvariant();
        }

        const int GeoClassNation = 16;
        const int GeoIso2 = 4;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern int GetUserGeoID(int geoClass);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern int GetGeoInfoW(int geoId, int geoType, StringBuilder data, int dataLength, int languageId);

        /// <summary>The OS geographic home country from Win32, offline. Empty when unavailable.</summary>
        static string WindowsGeoCountry()
        {
            var geoId = GetUserGeoID(GeoClassNation);
            if (geoId == -1)
                return string.Empty;
            var buffer = new StringBuilder(8);
            var length = GetGeoInfoW(geoId, GeoIso2, buffer, buffer.Capacity, 0);
            return length > 0 ? buffer.ToString() : string.Empty;
        }

        /// <summary>Approximate coordinates for a two-letter country code; Finland when unknown.</summary>
        public static RoomGeo ForCountry(string countryCode)
        {
            if (!string.IsNullOrWhiteSpace(countryCode) &&
                Countries.TryGetValue(countryCode.Trim(), out var found))
                return found;
            return new RoomGeo(DefaultLatitude, DefaultLongitude);
        }

        /// <summary>Manual coordinates using the zone's base offset, not the current DST offset.</summary>
        public static RoomGeo ManualGeo(float manualLatitude, TimeSpan baseOffset)
        {
            var latitude = Math.Min(90d, Math.Max(-90d, manualLatitude));
            return new RoomGeo(latitude, Math.Min(180d, Math.Max(-180d, baseOffset.TotalHours * 15d)));
        }

        /// <summary>Resolve the automatic region or the manual latitude. Manual longitude is the local
        /// time zone's standard meridian (15 degrees per base-offset hour), not the DST-adjusted
        /// clock; the solar calculation applies the date's own offset separately.</summary>
        public static RoomGeo Resolve(string mode, float manualLatitude, out string source)
        {
            if (string.Equals(mode, Manual, StringComparison.OrdinalIgnoreCase))
            {
                source = "manual";
                return ManualGeo(manualLatitude, TimeZoneInfo.Local.BaseUtcOffset);
            }

            var country = CurrentCountry();
            if (!string.IsNullOrWhiteSpace(country) &&
                Countries.TryGetValue(country.Trim(), out var found))
            {
                source = country.Trim().ToUpperInvariant();
                return found;
            }

            source = "default";
            return new RoomGeo(DefaultLatitude, DefaultLongitude);
        }
    }
}
