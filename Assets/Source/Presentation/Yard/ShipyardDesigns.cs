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
        private const string DeleteKeeps = "yard.deleteKeeps";
        private const string DeleteAnswer = "yard.delete";
        private const string ReplaceAsk = "yard.replaceAsk";
        private const string ReplaceReason = "yard.replaceNote";
        private const string SaveButton = "save";
        private const string LeaveAsk = "yard.leaveAsk";
        private const string LeaveReason = "yard.leaveNote";
        private const string LeaveSave = "yard.save";
        private const string LeaveAnswer = "yard.dontSave";
        private const string NameKeepsBoth = "yard.nameKeepBoth";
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
        // The list was opened, and has yet to show what is in it.
        private bool _unfilled;
        // The ship that the list was last marked for.
        private (int Revision, DesignHome Home, string Path) _marked;
        private int _choice;
        // A name is being looked up or written. Another tap has to wait for the answer.
        private bool _naming;
        private Task _saving = Task.CompletedTask;
        // What the player wants to open as soon as the bench is saved, and its file unless it is built in.
        private Action _next;
        private string _nextPath;
        // The design that the name view was opened for, and which opening it was.
        private DesignHome _named;
        private int _nameView;

        // Of the design on the bench, or where it would go.
        internal string DraftPath
        {
            get => _draft?.Home.Path ?? _newPath;
            set => _newPath = value;
        }
        // As the list knows it: a file, the built-in one, or null for a ship that is neither.
        private string OnBench => _draft.Home.Path ?? (_draft.Home.IsBuiltIn(_draft.Blueprint) ? DesignList.BuiltInPath : null);
        private DesignLibrary Library => new(Path.GetDirectoryName(_newPath), _catalog);

        private void PressSave()
        {
            ForgetNext();
            Save();
        }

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
            _saving = _draft.Home.Path != null ? SaveOpened(confirmed) : NameFirst();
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
                ship.Name = result.Ship.Name;
                Keep(home, path, ship);
                GoOn();
            }
            else
            {
                ForgetNext();
                if (!File.Exists(path))
                {
                    Forget(path);
                }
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
            if (this != null && !Closed && _draft.Home == home && home.Path == null && !_hud.Naming && (_next != null || !_hud.ListingDesigns))
            {
                await ShowNames(NameView.First, name);
            }
        }

        private async void EditName()
        {
            ForgetNext();
            LetGo();
            await ShowNames(_draft.Home.Path != null ? NameView.Saved : NameView.Draft, _draft.Blueprint.Name);
        }

        // The buttons show what the typed name allows, at first without the other designs. The tap reads the files again.
        private async Task ShowNames(string mode, string name)
        {
            _named = _draft.Home;
            _nameView++;
            // It takes the place of the list, which is no way back to the bench.
            var next = (_next, _nextPath);
            _hud.EditName(mode, name);
            (_next, _nextPath) = next;
            _hud.KnowNames(typed => UseOf(null, typed));
            var files = await Files();
            if (this != null && files != null && _hud.Naming)
            {
                _hud.KnowNames(typed => UseOf(files, typed));
            }
        }

        private bool Shows(int view) => _nameView == view && _hud.Naming;

        // The name view goes with its design, and has other answers once that gets a file or loses it.
        private void FollowName()
        {
            if (!_hud.Naming)
            {
                return;
            }
            if (_draft.Home != _named)
            {
                ForgetNext();
                _hud.CloseName();
            }
            else
            {
                _hud.FollowName(_draft.Home.Path != null);
            }
        }

        // Before the files are read, null stands for them.
        private NameUse UseOf(List<DesignEntry> files, string typed)
        {
            if (DesignLibrary.Normalize(typed, out var name) != DesignFault.None)
            {
                return NameUse.Wrong;
            }
            if (DesignLibrary.IsBuiltIn(name))
            {
                return name == _draft.Blueprint.Name ? NameUse.Kept : NameUse.BuiltIn;
            }
            var path = files == null ? null : DesignLibrary.Find(files, name)?.Path;
            return path == null || path == _draft.Home.Path ? NameUse.Free : path == _nextPath ? NameUse.Next : NameUse.Design;
        }

        private void TakeName(NameAct act, string typed)
        {
            if (_hud.Naming)
            {
                TakeName(act, typed, _nameView, _draft.Home);
            }
        }

        // What was tapped is about that design, even if it has to wait.
        private async void TakeName(NameAct act, string typed, int view, DesignHome home)
        {
            if (_naming || Closed || _draft.Home != home)
            {
                return;
            }
            LetGo();
            if (act == NameAct.Save && WaitsForTaps(() => TakeName(act, typed, view, home)))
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
            await Guard(() => act == NameAct.Rename ? Rename(name, view, home) : SaveAs(name, view, home));
        }

        private async Task Guard(Func<Task> work)
        {
            _naming = true;
            try
            {
                _saving = work();
                await _saving;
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
        private async Task Rename(string name, int view, DesignHome home)
        {
            var files = await Files();
            if (this == null || files == null)
            {
                return;
            }
            var target = DesignLibrary.Find(files, name);
            if (DesignLibrary.IsBuiltIn(name) || target != null && target.Path != home.Path)
            {
                if (Shows(view))
                {
                    _hud.RefuseName(target == null ? NameBuiltIn : NameUsed);
                }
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
                home.Rename(name);
                ShowName(home);
            }
            CloseName(view);
        }

        // Not one that was opened anew meanwhile.
        private void CloseName(int view)
        {
            if (Shows(view))
            {
                _hud.CloseName();
            }
        }

        private async Task SaveAs(string name, int view, DesignHome home)
        {
            var files = await Files();
            if (this == null || files == null || _draft.Home != home)
            {
                return;
            }
            var target = DesignLibrary.Find(files, name);
            var builtIn = DesignLibrary.IsBuiltIn(name);
            if (target == null && !builtIn)
            {
                await Write(name, null, view);
            }
            else if (!Shows(view))
            {
                // The player went back, so there is nobody left to ask.
                return;
            }
            else if (builtIn)
            {
                _hud.RefuseName(NameBuiltIn);
            }
            else if (target.Path == _draft.Home.Path)
            {
                _hud.ProposeName(DesignLibrary.Propose(files, name));
            }
            else if (target.Path == _nextPath)
            {
                _hud.RefuseName(NameKeepsBoth);
            }
            else
            {
                AskReplace(target, view);
            }
        }

        private void AskReplace(DesignEntry target, int view)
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
            }, () => _ = Guard(() => Write(target.Name, file, view)));
        }

        // The whole bench, into a new file or over another design. The file it came from stays as it was last saved.
        private async Task Write(string name, ShipFile target, int view)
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
            CloseName(view);
            _newPath = library.NewPath();
            var home = old.Path == null ? old : new DesignHome(ship);
            if (_draft.Home == old)
            {
                _draft.Settle(home);
            }
            ship.Name = result.Ship.Name;
            Keep(home, path, ship);
            GoOn();
            // Back may have led to the list meanwhile.
            RefreshDesigns();
        }

        private void Keep(DesignHome home, string path, ShipBlueprint ship)
        {
            if (_homes.TryGetValue(path, out var other) && other != home)
            {
                other.Forget();
            }
            _homes[path] = home;
            home.Keep(path, ship);
            ShowName(home);
        }

        private void Forget(string path)
        {
            if (_homes.Remove(path, out var home))
            {
                home.Forget();
                FollowName();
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

        // What was changed while it was written is not saved yet, so the ship stays.
        private void GoOn()
        {
            if (_next != null && !Placing && !_draft.Home.Differs(_draft.Blueprint))
            {
                Switch();
            }
            ForgetNext();
        }

        // Parts that still look for a place come first, so that Undo brings them back too.
        private void Switch()
        {
            if (!WaitsForTaps(Switch))
            {
                var next = _next;
                ForgetNext();
                next?.Invoke();
            }
        }

        // Whoever goes back to the bench stays with its ship. What is being saved still is.
        private void LeaveDesigns()
        {
            ForgetNext();
            _choice++;
        }

        // The ship may change while the list is open. Not with every move of a part in hand.
        private void MarkOnBench()
        {
            var now = (_draft.Revision, _draft.Home, _draft.Home.Path);
            if (_hud.ListingDesigns && !_holding && now != _marked)
            {
                _marked = now;
                _hud.MarkDesign(OnBench);
            }
        }

        private void ForgetNext()
        {
            (_next, _nextPath) = (null, null);
        }

        // Back from a name that stood between the bench and the next design.
        private void LeaveName()
        {
            if (_next != null)
            {
                ForgetNext();
                ListDesigns();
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
            var pending = !listing.IsCompleted;
            _unfilled |= !_hud.ListingDesigns;
            if (pending && !_hud.ListingDesigns)
            {
                _hud.ShowDesigns(name, Array.Empty<DesignEntry>(), OnBench);
            }
            var files = await listing;
            if (this != null && files != null && request == _listing && (!pending || _hud.ListingDesigns))
            {
                _hud.ShowDesigns(name, files, OnBench, _unfilled);
                _unfilled = false;
            }
        }

        // Null opens the built-in design. The list stays until the other ship is on the bench.
        private async void Open(ShipFile file)
        {
            ForgetNext();
            LetGo();
            var request = ++_choice;
            var written = DesignWrites.Written;
            var pending = !written.IsCompleted;
            await written;
            await _saving;
            if (this == null || Closed || request != _choice || !_hud.ListingDesigns)
            {
                return;
            }
            if (pending && file != null)
            {
                // As it is now, and so the question and the answer are about the same one.
                file = ShipFile.Find(file.Path, _catalog) ?? file;
            }
            if (OnBench == (file?.Path ?? DesignList.BuiltInPath))
            {
                _hud.CloseDesigns();
            }
            else if (Placing || _draft.Home.Differs(_draft.Blueprint))
            {
                AskLeave(file);
            }
            else
            {
                LoadDesign(file);
            }
        }

        private void AskLeave(ShipFile file)
        {
            var name = file == null ? _example.Name : file.Name;
            Ask(opener: null, text => new QuestionText
            {
                Level = MessageLevel.Warning,
                Title = _ => text.Get(LeaveAsk),
                Reason = text.Format(LeaveReason, DesignName, RoleText.Literal(name)),
                Save = text.Get(LeaveSave),
                Do = text.Get(LeaveAnswer),
                // Undo brings the ship back.
                Role = ButtonRole.TakeLight,
                Sign = Question.Onward
            }, () => Go(Switch), keeping: () => Go(Save));

            void Go(Action first)
            {
                (_next, _nextPath) = (() => LoadDesign(file), file?.Path);
                first();
            }
        }

        private void LoadDesign(ShipFile file)
        {
            if (file == null)
            {
                LoadExample(false);
                _hud.CloseDesigns();
                return;
            }
            var result = Library.Load(file);
            if (result.Fault != DesignFault.None)
            {
                // The design on the bench stays as it was.
                Debug.LogWarning($"Could not open the draft: {result.Fault}", this);
                _hud.Notify(OpenFailed, MessageLevel.Error);
                RefreshDesigns();
                return;
            }
            var home = _homes.TryGetValue(file.Path, out var known) ? known : new DesignHome(result.Ship);
            Replace(result.Ship, home);
            Keep(home, file.Path, _draft.Blueprint);
            _hud.CloseDesigns();
        }

        private void AskDelete(ShipFile file, string name)
        {
            // This version cannot open it, but the ship may be whole.
            var reason = file.Path == _draft.Home.Path ? DeleteKeeps
                : file.Fault is ShipFault.Newer or ShipFault.UnknownPart ? DeleteNewer : DeleteReason;
            Ask(opener: null, text => new QuestionText
            {
                Level = MessageLevel.Warning,
                Title = written => text.Format(DeleteAsk, DesignName, written),
                Reason = text.Get(reason),
                Do = text.Get(DeleteAnswer),
                Name = name,
                Role = ButtonRole.Take,
                Sign = Question.Bin
            }, () => Delete(file));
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
                _hud.DropDesign(file.Path, RefreshDesigns);
                return;
            }
            RefreshDesigns();
        }

        private void RefreshDesigns()
        {
            if (this != null && _hud.ListingDesigns)
            {
                ListDesigns();
            }
        }

        private static ShipBlueprint Copy(ShipBlueprint ship) => JsonUtility.FromJson<ShipBlueprint>(JsonUtility.ToJson(ship));
    }
}
