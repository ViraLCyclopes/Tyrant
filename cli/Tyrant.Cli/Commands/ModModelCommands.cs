using System.ComponentModel;
using Spectre.Console;
using Spectre.Console.Cli;
using Tyrant.Core.ModelReplacements;
using Tyrant.Core.Mods;
using Tyrant.Core.Rigging;
using Tyrant.Framework.Core;

namespace Tyrant.Cli.Commands;

// Model replacements: the same operations as the app's Replace model in a mod and the mod editor's model page.

public sealed class ModReplaceModelCommand : Command<ModReplaceModelCommand.Settings>
{
    public sealed class Settings : ModSettings
    {
        [CommandArgument(1, "<TARGET>")]
        [Description("The species id, e.g. Carcharodontosaurus (with --skin, the skin's species is used).")]
        public string Target { get; set; } = "";

        [CommandArgument(2, "<FILE>")]
        [Description("Your model: a .glb from Blender, or an .fbx (converted by Blender).")]
        public string File { get; set; } = "";

        [CommandOption("--skin <SKIN>")]
        [Description("Give this skin its own model instead of replacing the species' model.")]
        public string? Skin { get; set; }

        [CommandOption("--keep-rig")]
        [Description("Keep the destination's rig edit whatever the model's bones say (as before).")]
        public bool KeepRig { get; set; }

        [CommandOption("--use-file-rig")]
        [Description("Use the model's skeleton even when it is the game's (removes the rig edit).")]
        public bool UseFileRig { get; set; }

        [CommandOption("--dry-run")]
        [Description("Print the rig edit the model brings and save nothing.")]
        public bool DryRun { get; set; }

        public override ValidationResult Validate() =>
            KeepRig && UseFileRig ? ValidationResult.Error("--keep-rig and --use-file-rig cannot be used together: choose one.") : base.Validate();
    }

    public override int Execute(CommandContext context, Settings settings)
    {
        var (ws, install) = CliServices.OpenWorkspace(settings);
        var mod = ModProject.Open(ws, settings.Id);
        var (index, species) = (CliServices.LoadIndex(ws, install), ModCli.RequireSpeciesFor(ws, install, mod));
        var (file, target) = (Path.GetFullPath(settings.File), settings.Skin is null ? settings.Target : null);
        Func<Tyrant.Core.Blender.IModelConverter> converter = () => new Tyrant.Core.Blender.BlenderService(CliServices.Blender).Converter(ws);
        var choice = settings.KeepRig ? ModelRigChoice.KeepCurrent : settings.UseFileRig ? ModelRigChoice.UseFile : ModelRigChoice.Auto;
        var preview = mod.PreviewModelRig(ws, install, index, species, CliServices.AssetReader, file, target, null, settings.Skin, converter);
        if (choice == ModelRigChoice.KeepCurrent)
            Console.WriteLine(settings.DryRun ? "Rig edit: the current one would be kept (--keep-rig)" : "Rig edit: the current one is kept (--keep-rig)");
        else
        {
            PrintRig(preview, file, choice, settings.DryRun);
            foreach (var w in preview.Warnings) Console.WriteLine($"  WARN   {w}");
        }
        // The errors of the rig edit that would be saved: the file's (--use-file-rig), the current one (--keep-rig), or Auto's.
        var errors = choice switch
        {
            ModelRigChoice.UseFile => preview.ErrorsIfUseFile,
            ModelRigChoice.KeepCurrent => preview.ErrorsIfKeep,
            _ => preview.Errors,
        };
        foreach (var e in errors) Console.WriteLine($"  ERROR  {e}");
        if (errors.Count > 0)
        {
            // The current rig edit, kept, is the one that breaks a rule: its error says how to clear it.
            var keepsCurrent = choice switch
            {
                ModelRigChoice.KeepCurrent => true,
                ModelRigChoice.UseFile => RigEdit.Hash(preview.Reading.Rig) == RigEdit.Hash(preview.Current),
                _ => !preview.Changes,
            };
            Console.WriteLine(keepsCurrent ? "Nothing was saved." : "Nothing was saved: fix the rig edit (or use --keep-rig to leave the destination's as it is).");
            return ExitCodes.Error;
        }
        if (settings.DryRun) return ExitCodes.Ok;
        var report = mod.ReplaceModel(install, index, species, CliServices.AssetReader, file, target, null, settings.Skin, converter,
            rigChoice: choice, ws: ws);
        mod.RefreshHeadRigs(ws, install, index, species, CliServices.AssetReader);
        Console.WriteLine($"Added the model to '{settings.Id}': {string.Join(", ", report.Lods.Select((l, i) => $"LOD {i} {l.Vertices:N0} vertices"))}.");
        foreach (var warning in report.Warnings) Console.WriteLine($"  WARN   {warning}");
        return ExitCodes.Ok;
    }

    /// <summary>Where the rig edit comes from, its bones, and (when the model has the game's skeleton) that the current one is kept.</summary>
    private static void PrintRig(ModelRigPreview preview, string file, ModelRigChoice choice, bool dryRun)
    {
        var reading = preview.Reading;
        var count = $"{reading.Rig.Count} bone{(reading.Rig.Count == 1 ? "" : "s")}";
        Console.WriteLine("Rig edit: " + (reading.Source switch
        {
            RigSource.Saved => "same as the current one",
            RigSource.GameSkeleton => "the model has the game's skeleton",
            _ when !preview.Changes && preview.Current is not null => "same as the current one",
            RigSource.RigFile => $"from {Path.GetFileName(ModelRigReader.RigFilePathFor(file))} ({count})",
            _ => $"from the model's bones ({count})",
        }));
        foreach (var (bone, offset) in reading.Rig.OrderBy(p => p.Key, StringComparer.Ordinal)) Console.WriteLine("  " + RigText.Describe(bone, offset));
        if (choice == ModelRigChoice.Auto && preview.Question == ModelRigQuestion.KeepOrRemove)
            Console.WriteLine($"{(dryRun ? "Would keep" : "Kept")} the current rig edit (the model has the game's skeleton); --use-file-rig removes it.");
        else if (choice == ModelRigChoice.Auto && preview.Question == ModelRigQuestion.UseOrKeep)
            Console.WriteLine($"{(dryRun ? "Would replace" : "Replaced")} the current rig edit with the model's; --keep-rig keeps the current one.");
    }
}

public sealed class ModRemoveModelCommand : Command<ModRemoveModelCommand.Settings>
{
    public sealed class Settings : ModSettings
    {
        [CommandArgument(1, "<TARGET>")]
        [Description("The species id whose model the mod replaces.")]
        public string Target { get; set; } = "";

        [CommandOption("--skin <SKIN>")]
        [Description("Make this skin use the species model again.")]
        public string? Skin { get; set; }
    }

    public override int Execute(CommandContext context, Settings settings)
    {
        var (ws, _) = CliServices.OpenWorkspace(settings);
        ModProject.Open(ws, settings.Id).RemoveModel(settings.Target, settings.Skin);
        Console.WriteLine(settings.Skin is null ? $"'{settings.Id}' no longer replaces {settings.Target}'s model." : $"'{settings.Skin}' uses the species model again.");
        return ExitCodes.Ok;
    }
}

public sealed class ModRebuildModelsCommand : Command<ModSettings>
{
    public override int Execute(CommandContext context, ModSettings settings)
    {
        var (ws, install) = CliServices.OpenWorkspace(settings);
        var mod = ModProject.Open(ws, settings.Id);
        var index = CliServices.LoadIndex(ws, install);
        var species = ModCli.RequireSpeciesFor(ws, install, mod);
        var failed = false;
        foreach (var (speciesId, file) in mod.ModelEntries())
        {
            var report = ModelBuilder.Build(mod.Dir, file, CliServices.AssetReader.ReadPrefabModel(install, ModProject.ResolveModelTarget(index, species, speciesId, null).Prefab), null, mod.RigOfFile(file));
            failed |= report.Errors.Count > 0;
            Console.WriteLine($"  {speciesId}: {(report.Errors.Count == 0 ? $"{report.Lods.Count} LOD(s)" : string.Join(" ", report.Errors))}");
        }
        return failed ? ExitCodes.Error : ExitCodes.Ok;
    }
}

public sealed class ModRemoveUnusedModelsCommand : Command<ModRemoveUnusedModelsCommand.Settings>
{
    public sealed class Settings : ModSettings
    {
        [CommandOption("--dry-run")]
        [Description("Only show which models are unused and how large they are.")]
        public bool DryRun { get; set; }
    }

    public override int Execute(CommandContext context, Settings settings)
    {
        var (ws, _) = CliServices.OpenWorkspace(settings);
        var mod = ModProject.Open(ws, settings.Id);
        var unused = mod.UnusedModels();
        if (unused.Count == 0)
        {
            Console.WriteLine($"'{settings.Id}' uses all its models.");
            return ExitCodes.Ok;
        }
        foreach (var model in unused) Console.WriteLine($"  {Megabytes(model.Bytes)}  {model.File}");
        var what = $"{unused.Count} unused model{(unused.Count == 1 ? "" : "s")} ({Megabytes(unused.Sum(m => m.Bytes))})";
        if (settings.DryRun)
        {
            Console.WriteLine($"Would move {what} to the Recycle Bin.");
            return ExitCodes.Ok;
        }
        var kept = mod.RemoveUnusedModels().Kept;
        foreach (var file in kept) Console.WriteLine($"  stayed  {file}");
        Console.WriteLine($"Moved {what} to the Recycle Bin{(kept.Count == 0 ? "" : $", except {kept.Count} file(s)")}.");
        return kept.Count == 0 ? ExitCodes.Ok : ExitCodes.Error;
    }

    private static string Megabytes(long bytes) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{bytes / 1048576.0:0.0} MB");
}
