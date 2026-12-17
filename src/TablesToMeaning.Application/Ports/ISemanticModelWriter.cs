using TablesToMeaning.Domain.Interchange;

namespace TablesToMeaning.Application.Ports;

/// <summary>Writes the semantic models of other tools: Apache Ossie (YAML) and Wren AI's MDL (JSON).</summary>
public interface ISemanticModelWriter
{
    /// <summary>Serializes an Ossie model. The output is deterministic for a given model.</summary>
    /// <param name="model">The model.</param>
    /// <returns>YAML text.</returns>
    string ToOssieYaml(OssieModel model);

    /// <summary>Serializes a Wren manifest. The output is deterministic for a given manifest.</summary>
    /// <param name="manifest">The manifest.</param>
    /// <returns>JSON text.</returns>
    string ToMdlJson(MdlManifest manifest);
}
