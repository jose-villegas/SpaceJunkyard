using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Shared.Localization;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Messages;
using SpaceJunkyard.World.Ships;
using UnityEngine;

namespace SpaceJunkyard.Presentation.Yard
{
    // The design on the bench and the player's others: its name, saving, opening and deleting.
    internal sealed partial class Shipyard
    {
        private const string DeleteAsk = "yard.deleteAsk";
        private const string DeleteReason = "yard.deleteNote";
        private const string DeleteNewer = "yard.deleteNewer";
        private const string DeleteAnswer = "yard.delete";
        private const string ReplaceAsk = "yard.replaceAsk";
        private const string ReplaceReason = "yard.replaceNote";
        private const string NameLong = "yard.nameLong";
        private const string NameBlank = "yard.nameBlank";
        private const string NameBuiltIn = "yard.nameBuiltIn";
        private const string NameUsed = "yard.nameUsed";
        private const string SaveFailed = "yard.saveFailed";
        private const string OpenFailed = "yard.openFailed";
        private const string DesignName = "name";

        // One home for each file, so that a rename or a delete reaches every step of Undo.
        private readonly Dictionary<string, DesignHome> _homes = new();
        // Where the next new design goes.
        private string _newPath;
        private int _listing;
        // A name is being looked up or written. Another tap has to wait for the answer.
        private bool _naming;

        // Of the design on the bench, or where it would go.
        internal string DraftPath
        {
            get => _draft?.Home.Path ?? _newPath;
            set => _newPath = value;
        }
        private DesignLibrary Library => new(Path.GetDirectoryName(_newPath), _catalog);

        private void Save()
        {
            LetGo();
            if (WaitsForTaps(Save))
            {
                return;
            }
            var ask = false;
            AskBeforeSaving(ref ask);
            if (!ask)
            {
                SaveDesign();
            }
        }

        private void SaveDesign(ShipFile confirmed = null)
        {
            _ = _draft.Home.Path != null ? SaveOpened(confirmed) : NameFirst();
        }

        private async Task SaveOpened(ShipFile confirmed)
        {
            var (home, path, ship) = (_draft.Home, _draft.Home.Path, Copy(_draft.Blueprint));
            var result = await DesignWrites.Save(Library, path, ship, false, propose: true, confirmed: confirmed);
            if (this == null)
            {
                return;
            }
            if (result.Fault == DesignFault.None)
            {
                Keep(home, path, result.Ship.Name);
            }
            else if (!File.Exists(path))
            {
                Forget(path);
            }
            RefreshDesigns();
        }

        private async Task NameFirst()
        {
            var (home, name) = (_draft.Home, _draft.Blueprint.Name);
            if (!home.Named && await Files() is { } files && DesignLibrary.IsTaken(files, name))
            {
                name = DesignLibrary.Propose(files, name);
            }
            // The player may have gone on while many designs were read.
            if (this != null && !Closed && _draft.Home == home && home.Path == null && !_hud.Naming && !_hud.ListingDesigns)
            {
                _hud.EditName(NameView.First, name);
                await KnowNames();
            }
        }

        private async void EditName()
        {
            LetGo();
            _hud.EditName(_draft.Home.Path != null ? NameView.Saved : NameView.Draft, _draft.Blueprint.Name);
            await KnowNames();
        }

        // So that the buttons can show what the typed name allows. The tap reads the files again.
        private async Task KnowNames()
        {
            var files = await Files();
            if (this != null && files != null && _hud.Naming)
            {
                _hud.KnowNames(typed => UseOf(files, typed));
            }
        }

        private NameUse UseOf(List<DesignEntry> files, string typed)
        {
            if (DesignLibrary.Normalize(typed, out var name) != DesignFault.None)
            {
                return NameUse.Free;
            }
            return DesignLibrary.IsBuiltIn(name) ? NameUse.BuiltIn
                : DesignLibrary.Find(files, name) is { } target && target.Path != _draft.Home.Path ? NameUse.Design : NameUse.Free;
        }

        private async void TakeName(NameAct act, string typed)
        {
            if (_naming || Closed)
            {
                return;
            }
            LetGo();
            if (act == NameAct.Save && WaitsForTaps(() => TakeName(act, typed)))
            {
                return;
            }
            if (DesignLibrary.Normalize(typed, out var name) is var fault && fault != DesignFault.None)
            {
                _hud.RefuseName(fault == DesignFault.TooLong ? NameLong : NameBlank);
                return;
            }
            if (act == NameAct.Keep)
            {
                NameDraft(name);
                return;
            }
            await Guard(() => act == NameAct.Rename ? Rename(name) : SaveAs(name));
        }

        private async Task Guard(Func<Task> work)
        {
            _naming = true;
            try
            {
                await work();
            }
            finally
            {
                _naming = false;
            }
        }

        private void NameDraft(string name)
        {
            if (name != _draft.Blueprint.Name)
            {
                if (DesignLibrary.IsBuiltIn(name))
                {
                    _hud.RefuseName(NameBuiltIn);
                    return;
                }
                _draft.Rename(name);
                _draft.Home.Named = true;
                Refresh();
            }
            _hud.CloseName();
        }

        // Only the name in the file. What changed on the bench still needs Save.
        private async Task Rename(string name)
        {
            var home = _draft.Home;
            var files = await Files();
            if (this == null || files == null)
            {
                return;
            }
            var target = DesignLibrary.Find(files, name);
            if (DesignLibrary.IsBuiltIn(name) || target != null && target.Path != home.Path)
            {
                _hud.RefuseName(target == null ? NameBuiltIn : NameUsed);
                return;
            }
            if (files.Find(file => file.Path == home.Path) is not { } entry)
            {
                _hud.Notify(SaveFailed, MessageLevel.Error);
                return;
            }
            if (entry.Name != name)
            {
                var result = await DesignWrites.Rename(Library, entry.Inspect(), name);
                if (this == null || result.Fault != DesignFault.None)
                {
                    return;
                }
                Keep(home, home.Path, name);
            }
            _hud.CloseName();
        }

        private async Task SaveAs(string name)
        {
            var files = await Files();
            if (this == null || files == null)
            {
                return;
            }
            var target = DesignLibrary.Find(files, name);
            if (DesignLibrary.IsBuiltIn(name))
            {
                _hud.RefuseName(NameBuiltIn);
            }
            else if (target == null)
            {
                await Write(name, null);
            }
            else if (target.Path == _draft.Home.Path)
            {
                _hud.ProposeName(DesignLibrary.Propose(files, name));
            }
            else
            {
                AskReplace(target);
            }
        }

        private void AskReplace(DesignEntry target)
        {
            var file = target.Inspect();
            Ask(NameView.SaveButton, text => new QuestionText
            {
                Level = MessageLevel.Warning,
                Title = written => text.Format(ReplaceAsk, DesignName, written),
                Reason = text.Get(ReplaceReason),
                Do = text.Get(NameView.ReplaceWord),
                Name = target.Name,
                Role = ButtonRole.Take,
                Sign = Question.Disk
            }, () => _ = Guard(() => Write(target.Name, file)));
        }

        // The whole bench, into a new file or over another design. The file it came from stays as it was last saved.
        private async Task Write(string name, ShipFile target)
        {
            var (library, old, ship) = (Library, _draft.Home, Copy(_draft.Blueprint));
            ship.Name = name;
            var path = target?.Path ?? (File.Exists(_newPath) ? library.NewPath() : _newPath);
            var result = await (target == null
                ? DesignWrites.Save(library, path, ship, true)
                : DesignWrites.Replace(library, target, ship));
            if (this == null || result.Fault != DesignFault.None)
            {
                return;
            }
            _newPath = library.NewPath();
            var home = old.Path == null ? old : new DesignHome(name);
            if (_draft.Home == old)
            {
                _draft.Settle(home);
            }
            Keep(home, path, result.Ship.Name);
            _hud.CloseName();
        }

        private void Keep(DesignHome home, string path, string name)
        {
            if (_homes.TryGetValue(path, out var other) && other != home)
            {
                other.Forget();
            }
            _homes[path] = home;
            home.Keep(path, name);
            ShowName(home);
        }

        private void Forget(string path)
        {
            if (_homes.Remove(path, out var home))
            {
                home.Forget();
            }
        }

        private void ShowName(DesignHome home)
        {
            if (_draft.Home == home)
            {
                _draft.AcceptSavedName(home.Name);
                ShowDraft();
            }
        }

        // Null if the designs cannot be read now, which was said.
        private async Task<List<DesignEntry>> Files()
        {
            try
            {
                return await DesignWrites.List(Library);
            }
            catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
            {
                if (this != null)
                {
                    _hud.Notify(OpenFailed, MessageLevel.Error);
                }
                return null;
            }
        }

        private async void ListDesigns()
        {
            LetGo();
            var request = ++_listing;
            var name = _example?.Name ?? DesignLibrary.BuiltIn;
            var listing = Files();
            var opening = !_hud.ListingDesigns;
            var pending = !listing.IsCompleted;
            if (pending && opening)
            {
                _hud.ShowDesigns(name, Array.Empty<DesignEntry>());
            }
            var files = await listing;
            if (this != null && files != null && request == _listing && (!pending || _hud.ListingDesigns))
            {
                _hud.ShowDesigns(name, files, opening);
            }
        }

        private async void Open(ShipFile file)
        {
            LetGo();
            var request = ++_listing;
            var written = DesignWrites.Written;
            var pending = !written.IsCompleted;
            await written;
            if (this == null || Closed || request != _listing)
            {
                return;
            }
            var result = Library.Load(file, latest: pending);
            if (result.Fault != DesignFault.None)
            {
                // The design on the bench stays as it was.
                Debug.LogWarning($"Could not open the draft: {result.Fault}", this);
                _hud.Notify(OpenFailed, MessageLevel.Error);
                return;
            }
            var home = _homes.TryGetValue(file.Path, out var known) ? known : new DesignHome(result.Ship.Name);
            Replace(result.Ship, home);
            Keep(home, file.Path, result.Ship.Name);
        }

        private void AskDelete(ShipFile file, string name)
        {
            // This version cannot open it, but the ship may be whole.
            var hope = file.Fault is ShipFault.Newer or ShipFault.UnknownPart;
            Ask(opener: "design-saved-delete", text => new QuestionText
            {
                Level = MessageLevel.Warning,
                Title = written => text.Format(DeleteAsk, DesignName, written),
                Reason = text.Get(hope ? DeleteNewer : DeleteReason),
                Do = text.Get(DeleteAnswer),
                Name = name,
                Role = ButtonRole.Take,
                Sign = Question.Bin
            }, () => Delete(file), fromList: true);
        }

        private async void Delete(ShipFile file)
        {
            var result = await DesignWrites.Delete(Library, file);
            if (this == null)
            {
                return;
            }
            if (result.Fault == DesignFault.None)
            {
                Forget(file.Path);
            }
            RefreshDesigns();
        }

        private void RefreshDesigns()
        {
            if (_hud.ListingDesigns)
            {
                ListDesigns();
            }
        }

        private static ShipBlueprint Copy(ShipBlueprint ship) => JsonUtility.FromJson<ShipBlueprint>(JsonUtility.ToJson(ship));
    }
}
