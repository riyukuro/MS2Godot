using System;
using System.Collections.Generic;
using Ms2.Formats.Model;

namespace Ms2Godot;

/// <summary>
/// The meshes a lamp's lit part is known by. The field build draws and reads a skinned mesh as a copy at the file's pose
/// (ModelData.Posed, FieldBuilder.LoadAsset), while FieldProps draws a model that animates itself from the model's own
/// meshes; a traced lamp's part is kept under both, so either draw finds its kind. Names no Godot type.
/// </summary>
public static class LampPartKeys
{
    /// <summary>Adds the field's drawn mesh of model mesh <paramref name="index"/> to <paramref name="lit"/>, and the model's
    /// own mesh too when the drawn one is a posed copy of it.</summary>
    public static void Add(List<ModelMesh> lit, ModelData data, int index, ModelMesh drawn)
    {
        lit.Add(drawn);
        if (data != null && index < data.Meshes.Count && !ReferenceEquals(data.Meshes[index], drawn)) lit.Add(data.Meshes[index]);
    }
}
