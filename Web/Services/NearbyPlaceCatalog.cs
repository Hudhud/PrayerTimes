using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using Application.Calendars;
using Microsoft.Net.Http.Headers;

namespace Web.Services;

internal sealed class NearbyPlaceCatalog
{
    public const string Path = "/data/nearby-places-v1.json";

    public NearbyPlaceCatalog(PrayerPlaceDirectory directory)
    {
        using var data = new MemoryStream();
        // This JSON is served as a data response. Keep names in UTF-8 for a smaller download.
        using var writer = new Utf8JsonWriter(data, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        writer.WriteStartArray();
        WritePlaces(danish: true);
        WritePlaces(danish: false);
        writer.WriteEndArray();
        writer.Flush();

        Bytes = data.ToArray();
        ETag = new EntityTagHeaderValue($"\"{Convert.ToHexString(SHA256.HashData(Bytes))}\"", isWeak: true);

        void WritePlaces(bool danish)
        {
            writer.WriteStartArray();
            foreach (var place in directory.NamedPlaces)
            {
                if ((place.CountryCode == "DK") != danish)
                {
                    continue;
                }
                writer.WriteStartArray();
                writer.WriteStringValue(place.Id);
                writer.WriteStringValue(place.Name);
                writer.WriteNumberValue(place.Latitude);
                writer.WriteNumberValue(place.Longitude);
                writer.WriteEndArray();
            }
            writer.WriteEndArray();
        }
    }

    public byte[] Bytes { get; }
    public EntityTagHeaderValue ETag { get; }
}
