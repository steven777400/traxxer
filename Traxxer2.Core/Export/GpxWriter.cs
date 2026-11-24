using System.Globalization;
using System.Text;
using System.Xml;
using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Export;

/// <summary>Writes a saved walk as a GPX 1.1 document, with elevation and time on each track point when known.</summary>
public static class GpxWriter
{
    const string GpxNamespace = "http://www.topografix.com/GPX/1/1";
    const string Creator = "Traxxer2";

    public static string Write(WalkSummary walk)
    {
        ArgumentNullException.ThrowIfNull(walk);

        var builder = new StringBuilder();
        var settings = new XmlWriterSettings
        {
            Indent = true,
            Encoding = new UTF8Encoding(false),
            OmitXmlDeclaration = false,
        };

        using (var writer = XmlWriter.Create(new Utf8StringWriter(builder), settings))
        {
            writer.WriteStartDocument();
            writer.WriteStartElement("gpx", GpxNamespace);
            writer.WriteAttributeString("version", "1.1");
            writer.WriteAttributeString("creator", Creator);

            var name = string.IsNullOrWhiteSpace(walk.Name) ? null : walk.Name;

            writer.WriteStartElement("metadata", GpxNamespace);
            if (name is not null)
                writer.WriteElementString("name", GpxNamespace, name);
            writer.WriteElementString("time", GpxNamespace, FormatTime(walk.StartedAt));
            writer.WriteEndElement();

            foreach (var stop in walk.Stops)
                WriteStop(writer, stop);

            foreach (var uTurn in UTurnDetector.Find(walk.Points, walk.Stops))
                WriteUTurn(writer, uTurn);

            writer.WriteStartElement("trk", GpxNamespace);
            if (name is not null)
                writer.WriteElementString("name", GpxNamespace, name);
            // Each stretch between resumes is its own segment, so GPX apps do not join them with a line the user never walked.
            foreach (var section in TrackSections.Split(walk.Points, walk.ResumeIndexes).Walked)
            {
                writer.WriteStartElement("trkseg", GpxNamespace);

                foreach (var point in section)
                {
                    writer.WriteStartElement("trkpt", GpxNamespace);
                    writer.WriteAttributeString("lat", point.Latitude.ToString("0.0#######", CultureInfo.InvariantCulture));
                    writer.WriteAttributeString("lon", point.Longitude.ToString("0.0#######", CultureInfo.InvariantCulture));

                    if (point.Altitude is { } altitude && double.IsFinite(altitude))
                        writer.WriteElementString("ele", GpxNamespace, altitude.ToString("0.0#", CultureInfo.InvariantCulture));

                    if (point.Timestamp != default)
                        writer.WriteElementString("time", GpxNamespace, FormatTime(point.Timestamp));

                    writer.WriteEndElement();
                }

                writer.WriteEndElement();
            }

            writer.WriteEndElement();
            writer.WriteEndElement();
            writer.WriteEndDocument();
        }

        return builder.ToString();
    }

    // A stop is a waypoint, so GPX apps show it as a place on the map rather than as part of the route.
    static void WriteStop(XmlWriter writer, WalkStop stop)
    {
        writer.WriteStartElement("wpt", GpxNamespace);
        writer.WriteAttributeString("lat", stop.Location.Latitude.ToString("0.0#######", CultureInfo.InvariantCulture));
        writer.WriteAttributeString("lon", stop.Location.Longitude.ToString("0.0#######", CultureInfo.InvariantCulture));

        if (stop.Location.Altitude is { } altitude && double.IsFinite(altitude))
            writer.WriteElementString("ele", GpxNamespace, altitude.ToString("0.0#", CultureInfo.InvariantCulture));

        writer.WriteElementString("time", GpxNamespace, FormatTime(stop.StartedAt));
        writer.WriteElementString("name", GpxNamespace, "Stop");
        writer.WriteElementString("desc", GpxNamespace,
            $"Stopped for {Math.Round(stop.Duration.TotalSeconds).ToString("0", CultureInfo.InvariantCulture)} s");
        writer.WriteEndElement();
    }

    // Like a stop, a U-turn is a waypoint: the far end of an out-and-back, where the track turned back on its own path.
    static void WriteUTurn(XmlWriter writer, Location uTurn)
    {
        writer.WriteStartElement("wpt", GpxNamespace);
        writer.WriteAttributeString("lat", uTurn.Latitude.ToString("0.0#######", CultureInfo.InvariantCulture));
        writer.WriteAttributeString("lon", uTurn.Longitude.ToString("0.0#######", CultureInfo.InvariantCulture));

        if (uTurn.Altitude is { } altitude && double.IsFinite(altitude))
            writer.WriteElementString("ele", GpxNamespace, altitude.ToString("0.0#", CultureInfo.InvariantCulture));

        if (uTurn.Timestamp != default)
            writer.WriteElementString("time", GpxNamespace, FormatTime(uTurn.Timestamp));

        writer.WriteElementString("name", GpxNamespace, "U-turn");
        writer.WriteElementString("desc", GpxNamespace, "Turned back on the same path");
        writer.WriteEndElement();
    }

    static string FormatTime(DateTimeOffset time) =>
        time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    sealed class Utf8StringWriter(StringBuilder builder) : StringWriter(builder, CultureInfo.InvariantCulture)
    {
        public override Encoding Encoding => new UTF8Encoding(false);
    }
}
