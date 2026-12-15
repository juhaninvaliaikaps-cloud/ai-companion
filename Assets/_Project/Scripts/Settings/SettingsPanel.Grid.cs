using System;
using System.Collections.Generic;
using AICompanion.Core;

namespace AICompanion.Settings
{
    /// <summary>JUH-154: what the persona grid needs: duplicate, delete by id, history.</summary>
    public sealed partial class SettingsPanel
    {
        /// <summary>The persona cards for the grid, the active one marked.</summary>
        public List<PersonaCard> PersonaCards()
        {
            return PersonaGrid.Cards(PersonaCatalog.LoadDefault(Folder()).Entries, _settings != null ? _settings.PersonaId : string.Empty);
        }

        /// <summary>A copy of a persona with her picture, under a new id and "… copy" name. Doesn't switch to her.</summary>
        /// <summary>JUH-296: save the menu-only name into the encrypted persona file.</summary>
        public bool SetPersonaMenuName(string id, string value)
        {
            var catalog = PersonaCatalog.LoadDefault(Folder());
            var persona = catalog.Find(id);
            if (persona == null)
                return false;
            persona.MenuName = PersonaMenuNames.Clean(value);
            if (!PersonaStore.Save(PersonasFolderPath, persona))
            {
                SetStatus("Couldn't save the menu name on this PC.");
                return false;
            }

            return true;
        }

        public bool DuplicatePersona(string id, out string message)
        {
            var copy = StudioLoad(id);
            if (copy == null)
            {
                message = "That persona couldn't be read.";
                SetStatus(message);
                return false;
            }

            var catalog = PersonaCatalog.LoadDefault(Folder());
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < catalog.Entries.Count; i++)
            {
                var entry = catalog.Entries[i];
                if (entry != null && entry.Persona != null)
                    names.Add(entry.Persona.DisplayName ?? string.Empty);
            }

            var picture = copy.HasPicture ? StudioPicture(copy.Id) : null;
            var lore = LorebookStore.Load(PersonasFolderPath, copy.Id);
            copy.DisplayName = PersonaGrid.CopyName(copy.DisplayName, names.Contains);
            copy.MenuName = string.Empty;
            copy.Id = PersonaIds.Unique(copy.DisplayName, catalog.Contains);
            copy.HasPicture = false;
            if (picture != null && PersonaPictureStore.Save(PersonasFolderPath, copy.Id, picture))
                copy.HasPicture = true;
            if (lore != null)
                LorebookStore.Save(PersonasFolderPath, copy.Id, lore);
            if (!PersonaStore.Save(PersonasFolderPath, copy))
            {
                message = "Couldn't save the copy on this PC.";
                SetStatus(message);
                return false;
            }

            message = "Made " + copy.DisplayName + ".";
            SetStatus(message);
            SettingsRevision++;
            return true;
        }

        /// <summary>
        /// Deletes a persona. Happi is the one absolute default and cannot be deleted. Any other
        /// built-in is hidden with a marker, so it disappears until the user saves a copy again.
        /// </summary>
        public bool DeletePersonaById(string id, out string message)
        {
            var entry = PersonaCatalog.LoadDefault(Folder()).FindEntry(id);
            if (entry == null)
            {
                message = "That persona could not be found.";
                SetStatus(message);
                return false;
            }

            if (string.Equals(entry.Persona.Id, PersonaDefaults.HappiId, StringComparison.OrdinalIgnoreCase))
            {
                message = "Happi is the default persona and can't be deleted.";
                SetStatus(message);
                return false;
            }

            var wasActive = string.Equals(_settings.PersonaId, entry.Persona.Id, StringComparison.OrdinalIgnoreCase);
            PersonaStore.Delete(PersonasFolderPath, entry.Persona.Id);
            PersonaPictureStore.Delete(PersonasFolderPath, entry.Persona.Id);
            LorebookStore.Delete(PersonasFolderPath, entry.Persona.Id);
            PersonaCondensedCache.Clear(PersonasFolderPath, entry.Persona.Id);
            if (entry.BuiltIn)
                PersonaHiding.Hide(PersonasFolderPath, entry.Persona.Id);

            var name = string.IsNullOrWhiteSpace(entry.Persona.DisplayName) ? entry.Persona.Id : entry.Persona.DisplayName;
            message = "Deleted " + name + ".";
            if (wasActive)
                UsePersona(PersonaDefaults.HappiId);
            SetStatus(message);
            SettingsRevision++;
            return true;
        }

        /// <summary>The kept earlier versions of a persona, newest first.</summary>
        public List<PersonaVersion> PersonaVersions(string id)
        {
            return PersonaHistory.List(PersonasFolderPath, id);
        }
    }
}
