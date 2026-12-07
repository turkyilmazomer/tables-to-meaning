using System.Globalization;
using VDS.RDF;
using VDS.RDF.Parsing;
using VDS.RDF.Writing;

namespace TablesToMeaning.Infrastructure.Semantics;

/// <summary>Writes graphs as deterministic Turtle (sorted, compressed, LF line endings).</summary>
internal static class TurtleText
{
    public static string Write(IGraph graph)
    {
        var writer = new CompressingTurtleWriter(TurtleSyntax.W3C)
        {
            PrettyPrintMode = true,
            HighSpeedModePermitted = false,
            CompressionLevel = WriterCompressionLevel.High,
        };

        using var text = new System.IO.StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
        writer.Save(graph, text, leaveOpen: true);
        return text.ToString();
    }
}
