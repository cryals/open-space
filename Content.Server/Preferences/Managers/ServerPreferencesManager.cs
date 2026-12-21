// <Trauma>
using Content.Trauma.Common.Knowledge;
// </Trauma>
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Content.Server.Afk;
using Content.Server.Database;
using Content.Shared.Body;
using Content.Shared.CCVar;
using Content.Shared.Construction.Prototypes;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Content.Shared.Traits;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Utility;
// Arcane-Start
using Content.Arcane.Common.Preferences;
using Content.Arcane.Common.Sponsors;
// Arcane-End
using Content.Shared.Chat.Prototypes; // Arcane

namespace Content.Server.Preferences.Managers
{
    /// <summary>
    /// Sends <see cref="MsgPreferencesAndSettings"/> before the client joins the lobby.
    /// Receives <see cref="MsgSelectCharacter"/> and <see cref="MsgUpdateCharacter"/> at any time.
    /// </summary>
    public sealed partial class ServerPreferencesManager : IServerPreferencesManager, IPostInjectInit
    {
        [Dependency] private IServerNetManager _netManager = default!;
        [Dependency] private IConfigurationManager _cfg = default!;
        [Dependency] private IServerDbManager _db = default!;
        [Dependency] private IPlayerManager _playerManager = default!;
        [Dependency] private IAfkManager _afkManager = default!;
        [Dependency] private IDependencyCollection _dependencies = default!;
        [Dependency] private ILogManager _log = default!;
        [Dependency] private UserDbDataManager _userDb = default!;
        [Dependency] private IPrototypeManager _prototypeManager = default!;
        [Dependency] private IComponentFactory _componentFactory = default!; // Arcane
        [Dependency] private MarkingManager _marking = default!;
        [Dependency] private ISerializationManager _serialization = default!;
        private ISharedSponsorsManager? _sponsors; // Arcane

        // Cache player prefs on the server so we don't need as much async hell related to them.
        private readonly Dictionary<NetUserId, PlayerPrefData> _cachedPlayerPrefs =
            new();

        private ISawmill _sawmill = default!;

        // Arcane-Start: Per-user character slots, sponsors can have extra
        private int GetMaxUserCharacterSlots(NetUserId userId)
        {
            var maxSlots = _cfg.GetCVar(CCVars.GameMaxCharacterSlots);
            var extraSlots = _sponsors?.GetServerExtraCharSlots(userId) ?? 0;
            return maxSlots + extraSlots;
        }
        // Arcane-End

        public void Init()
        {
            IoCManager.Instance!.TryResolveType(out _sponsors); // Arcane
            _netManager.RegisterNetMessage<MsgPreferencesAndSettings>();
            _netManager.RegisterNetMessage<MsgSelectCharacter>(HandleSelectCharacterMessage);
            _netManager.RegisterNetMessage<MsgUpdateCharacter>(HandleUpdateCharacterMessage);
            _netManager.RegisterNetMessage<MsgDeleteCharacter>(HandleDeleteCharacterMessage);
            _netManager.RegisterNetMessage<MsgUpdateConstructionFavorites>(HandleUpdateConstructionFavoritesMessage);
            _sawmill = _log.GetSawmill("prefs");
        }

        private static TValue? TryDeserialize<TValue>(JsonDocument document) where TValue : class
        {
            try
            {
                return document.Deserialize<TValue>();
            }
            catch (JsonException)
            {
                return null;
            }
        }

        internal PlayerPreferences ConvertPreferences(Preference prefs)
        {
            var maxSlot = prefs.Profiles.Max(p => p.Slot) + 1;
            var profiles = new Dictionary<int, HumanoidCharacterProfile>(maxSlot);
            foreach (var profile in prefs.Profiles)
            {
                profiles[profile.Slot] = ConvertProfiles(profile);
            }

            var constructionFavorites = new List<ProtoId<ConstructionPrototype>>(prefs.ConstructionFavorites.Count);
            foreach (var favorite in prefs.ConstructionFavorites)
                constructionFavorites.Add(new ProtoId<ConstructionPrototype>(favorite));

            return new PlayerPreferences(profiles, prefs.SelectedCharacterSlot, Color.FromHex(prefs.AdminOOCColor), constructionFavorites);
        }

        internal HumanoidCharacterProfile ConvertProfiles(Profile profile)
        {

            // Arcane-Edit-Start: hidden legacy jobs must not consume the one visible high priority
            var jobs = profile.Jobs
                .Where(j => _prototypeManager.TryIndex<JobPrototype>(j.JobName, out var job) && job.SetPreference)
                .ToDictionary(j => new ProtoId<JobPrototype>(j.JobName), j => (JobPriority) j.Priority);
            // Arcane-Edit-End
            var antags = profile.Antags.Select(a => new ProtoId<AntagPrototype>(a.AntagName));
            var traits = profile.Traits.Select(t => new ProtoId<TraitPrototype>(t.TraitName));

            var sex = Sex.Male;
            if (Enum.TryParse<Sex>(profile.Sex, true, out var sexVal))
                sex = sexVal;

            var spawnPriority = (SpawnPriorityPreference) profile.SpawnPriority;

            var gender = sex == Sex.Male ? Gender.Male : Gender.Female;
            if (Enum.TryParse<Gender>(profile.Gender, true, out var genderVal))
                gender = genderVal;


            var markings =
                new Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>>();

            var species = profile.Species;
            if (!_prototypeManager.TryIndex<SpeciesPrototype>(species, out var speciesPrototype))
            {
                species = HumanoidCharacterProfile.DefaultSpecies;
                speciesPrototype = _prototypeManager.Index<SpeciesPrototype>(species);
            }

            // Arcane-Edit-Start: legacy profiles can carry a sex without a default sound
            ProtoId<EmoteSoundsPrototype> voice = profile.Voice ?? string.Empty;
            if (string.IsNullOrEmpty(voice.Id) || !_prototypeManager.HasIndex(voice))
            {
                var defaults = speciesPrototype.DefaultSoundsBySex;
                voice = (int) sex < defaults.Length ? defaults[(int) sex] : HumanoidCharacterProfile.DefaultVoice;
            }
            // Arcane-Edit-End

            if (profile.OrganMarkings?.RootElement is { } element)
            {
                var data = StoredOrganMarkings.ReadKnownLayers(element); // Arcane-Edit: deserialize all layers > deserialize only known layers
                markings = _serialization
                    .Read<Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>>>(
                        data,
                        notNullableOverride: true);
                ReconcileLegacyHair(profile, species, markings); // Arcane
                ReconcileLegacyBodyMarkings(profile, species, markings); // Arcane
            }
            else if (profile.Markings is { } profileMarkings && TryDeserialize<List<string>>(profileMarkings) is { } markingsRaw)
            {
                List<Marking> markingsList = new();

                foreach (var marking in markingsRaw)
                {
                    var parsed = Marking.ParseFromDbString(marking);

                    if (parsed is null) continue;

                    markingsList.Add(parsed.Value);
                }

                if (Marking.ParseFromDbString($"{profile.FacialHairName}@{profile.FacialHairColor}") is { } facialMarking) // Arcane-Edit: HairName/HairColor > FacialHairName/FacialHairColor
                    markingsList.Add(facialMarking);

                if (Marking.ParseFromDbString($"{LegacyHairStyleIds.ToCurrent(profile.HairName)}@{profile.HairColor}") is { } hairMarking) // Arcane
                    markingsList.Add(hairMarking);

                markings = _marking.ConvertMarkings(markingsList, species);
            }

            var loadouts = new Dictionary<string, RoleLoadout>();

            foreach (var role in profile.Loadouts)
            {
                var loadout = new RoleLoadout(role.RoleName)
                {
                    EntityName = role.EntityName,
                };

                foreach (var group in role.Groups)
                {
                    var groupLoadouts = loadout.SelectedLoadouts.GetOrNew(group.GroupName);
                    foreach (var profLoadout in group.Loadouts)
                    {
                        groupLoadouts.Add(new Loadout()
                        {
                            Prototype = profLoadout.LoadoutName,
                        });
                    }
                }

                loadouts[role.RoleName] = loadout;
            }

            return new HumanoidCharacterProfile(
                profile.CharacterName,
                profile.FlavorText,
                species,
                profile.Age,
                sex,
                voice,
                gender,
                new HumanoidCharacterAppearance
                (
                    Color.FromHex(profile.EyeColor),
                    Color.FromHex(profile.SkinColor),
                    markings, // Arcane-Edit: markings > markings,
                    profile.EarsAboveHair // Arcane
                ),
                spawnPriority,
                jobs,
                (PreferenceUnavailableMode) profile.PreferenceUnavailable,
                antags.ToHashSet(),
                traits.ToHashSet(),
                loadouts,
                // <Trauma>
                profile.BarkVoice ?? HumanoidProfileSystem.DefaultBarkVoice,
                // </Trauma>
                KnowledgeProfile.Verify(profile.KnowledgeMastery, _prototypeManager, _componentFactory) // Arcane-Edit: Verify(profile.KnowledgeMastery, _prototypeManager) > Verify(profile.KnowledgeMastery, _prototypeManager, _componentFactory)
            ) // Arcane-Edit
                // Arcane-Start: Restore saved character scale
                .WithScale(profile.Scale)
                // Extended flavor text
                .WithExtendedFlavor(new ExtendedFlavorText
                {
                    Character = profile.CharacterFlavorText,
                    Ooc = profile.OocFlavorText,
                    Tags = profile.TagsFlavorText,
                    Links = profile.LinksFlavorText,
                    Green = profile.GreenFlavorText,
                    Yellow = profile.YellowFlavorText,
                    Red = profile.RedFlavorText,
                    Nsfw = profile.NsfwFlavorText,
                    NsfwOoc = profile.NsfwOocFlavorText,
                    NsfwLinks = profile.NsfwLinksFlavorText,
                    NsfwTags = profile.NsfwTagsFlavorText,
                })
                .WithCustomization(CharacterCustomizationDb.Read(profile))
                /* // Open-Space-Edit-Start
                .WithErpPreference(Enum.IsDefined((ErpPreference) profile.ErpPreference) ? (ErpPreference) profile.ErpPreference : ErpPreference.No)
                */ // Open-Space-Edit-End
                // Arcane-End
                // Arcane-Edit-Start: use a sex-specific default voice and the latest title row per job
                .WithTtsVoice(string.IsNullOrEmpty(profile.TtsVoice)
                    ? HumanoidCharacterProfile.DefaultSexTtsVoice.GetValueOrDefault(sex, HumanoidCharacterProfile.DefaultTtsVoice)
                    : profile.TtsVoice)
                .WithJobAltTitles(profile.AltTitles.GroupBy(title => title.RoleName)
                    .ToDictionary(group => new ProtoId<JobPrototype>(group.Key),
                        group => new ProtoId<JobAlternateTitlePrototype>(group.OrderByDescending(title => title.Id).First().AlternateTitle)));
                // Arcane-Edit-End
        }

        private async void HandleSelectCharacterMessage(MsgSelectCharacter message)
        {
            var index = message.SelectedCharacterIndex;
            var userId = message.MsgChannel.UserId;

            if (!_cachedPlayerPrefs.TryGetValue(userId, out var prefsData) || !prefsData.PrefsLoaded)
            {
                Logger.WarningS("prefs", $"User {userId} tried to modify preferences before they loaded.");
                return;
            }

            if (index < 0 || index >= GetMaxUserCharacterSlots(userId)) // Arcane-Edit: MaxCharacterSlots > GetMaxUserCharacterSlots(userId)
            {
                return;
            }

            var curPrefs = prefsData.Prefs!;

            if (!curPrefs.Characters.ContainsKey(index))
            {
                // Non-existent slot.
                return;
            }

            prefsData.Prefs = new PlayerPreferences(curPrefs.Characters, index, curPrefs.AdminOOCColor, curPrefs.ConstructionFavorites);
            _afkManager.PlayerDidAction(message.MsgChannel);

            if (ShouldStorePrefs(message.MsgChannel.AuthType))
            {
                await _db.SaveSelectedCharacterIndexAsync(message.MsgChannel.UserId, message.SelectedCharacterIndex);
            }
        }

        private async void HandleUpdateCharacterMessage(MsgUpdateCharacter message)
        {
            var userId = message.MsgChannel.UserId;

            // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
            if (message.Profile == null)
                _sawmill.Error($"User {userId} sent a {nameof(MsgUpdateCharacter)} with a null profile in slot {message.Slot}.");
            else
            {
                await SetProfileWithBaselineAsync(userId, message.Slot, message.Profile, message.BaselineToken); // Arcane-Edit: SetProfile > SetProfileWithBaselineAsync with the editor token
                _afkManager.PlayerDidAction(message.MsgChannel);
            }
        }

        // Arcane-Edit-Start: commit the baseline-aware patch before refreshing the cache
        public Task SetProfile(NetUserId userId, int slot, HumanoidCharacterProfile profile)
        {
            return SetProfileWithBaselineAsync(userId, slot, profile, null);
        }
        // Arcane-Edit-End

        public async Task SetConstructionFavorites(NetUserId userId, List<ProtoId<ConstructionPrototype>> favorites)
        {
            if (!_cachedPlayerPrefs.TryGetValue(userId, out var prefsData) || !prefsData.PrefsLoaded)
            {
                _sawmill.Error($"Tried to modify user {userId} preferences before they loaded.");
                return;
            }

            var curPrefs = prefsData.Prefs!;
            prefsData.Prefs = new PlayerPreferences(curPrefs.Characters, curPrefs.SelectedCharacterIndex, curPrefs.AdminOOCColor, favorites);

            var session = _playerManager.GetSessionById(userId);
            if (ShouldStorePrefs(session.Channel.AuthType))
                await _db.SaveConstructionFavoritesAsync(userId, favorites);
        }

        // Arcane-Edit-Start: refresh editor baselines only after deleting the stored slot
        private async void HandleDeleteCharacterMessage(MsgDeleteCharacter message)
        {
            await DeleteProfileAsync(message.MsgChannel.UserId, message.Slot, message.BaselineToken);
            _afkManager.PlayerDidAction(message.MsgChannel);
        }
        // Arcane-Edit-End

        private async void HandleUpdateConstructionFavoritesMessage(MsgUpdateConstructionFavorites message)
        {
            var userId = message.MsgChannel.UserId;
            if (!_cachedPlayerPrefs.TryGetValue(userId, out var prefsData) || !prefsData.PrefsLoaded)
            {
                _sawmill.Warning($"User {userId} tried to modify preferences before they loaded.");
                return;
            }

            // Validate items in the message so that a modified client cannot freely store a gigabyte of arbitrary data.
            var validatedSet = new HashSet<ProtoId<ConstructionPrototype>>();
            foreach (var favorite in message.Favorites)
            {
                if (_prototypeManager.HasIndex(favorite))
                    validatedSet.Add(favorite);
            }

            var validatedList = message.Favorites;
            if (validatedSet.Count != message.Favorites.Count)
            {
                // A difference in counts indicates that unrecognized or duplicate IDs are present.
                _sawmill.Warning($"User {userId} sent invalid construction favorites.");
                validatedList = validatedSet.ToList();
            }

            var curPrefs = prefsData.Prefs!;
            prefsData.Prefs = new PlayerPreferences(curPrefs.Characters, curPrefs.SelectedCharacterIndex, curPrefs.AdminOOCColor, validatedList);
            _afkManager.PlayerDidAction(message.MsgChannel);

            if (ShouldStorePrefs(message.MsgChannel.AuthType))
            {
                await _db.SaveConstructionFavoritesAsync(userId, validatedList);
            }
        }

        // Should only be called via UserDbDataManager.
        public async Task LoadData(ICommonSession session, CancellationToken cancel)
        {
            if (!ShouldStorePrefs(session.Channel.AuthType))
            {
                // Don't store data for guests.
                var prefsData = new PlayerPrefData
                {
                    PrefsLoaded = true,
                    Prefs = new PlayerPreferences(
                        new[] { new KeyValuePair<int, HumanoidCharacterProfile>(0, HumanoidCharacterProfile.Random()) },
                        0, Color.Transparent, [])
                };

                _cachedPlayerPrefs[session.UserId] = prefsData;
            }
            else
            {
                var prefsData = new PlayerPrefData();
                var loadTask = LoadPrefs();
                _cachedPlayerPrefs[session.UserId] = prefsData;

                await loadTask;

                async Task LoadPrefs()
                {
                    // Arcane-Edit-Start: retain the raw baseline and version from a coherent read
                    var editing = await GetOrCreateProfileEditingAsync(session.UserId, cancel);
                    prefsData.Prefs = ConvertPreferences(editing.Preferences);
                    // Arcane-Edit-End
                    // Arcane-Start
                    prefsData.StoredProfiles = editing.Preferences.Profiles.ToDictionary(profile => profile.Slot);
                    prefsData.StoredVersions = editing.Versions;
                    // Arcane-End
                }
            }
        }

        public void FinishLoad(ICommonSession session)
        {
            // This is a separate step from the actual database load.
            // Sanitizing preferences requires play time info due to loadouts.
            // And play time info is loaded concurrently from the DB with preferences.
            var prefsData = _cachedPlayerPrefs[session.UserId];
            DebugTools.Assert(prefsData.Prefs != null);
            prefsData.Prefs = SanitizePreferences(session, prefsData.Prefs, _dependencies);
            CaptureEditorBaselines(prefsData, Guid.Empty); // Arcane

            prefsData.PrefsLoaded = true;

            SendEditorPreferences(session, prefsData); // Arcane-Edit: preferences message > preferences and matching baseline tokens
        }

        public void OnClientDisconnected(ICommonSession session)
        {
            _cachedPlayerPrefs.Remove(session.UserId);
        }

        public bool HavePreferencesLoaded(ICommonSession session)
        {
            return _cachedPlayerPrefs.ContainsKey(session.UserId);
        }


        /// <summary>
        /// Tries to get the preferences from the cache
        /// </summary>
        /// <param name="userId">User Id to get preferences for</param>
        /// <param name="playerPreferences">The user preferences if true, otherwise null</param>
        /// <returns>If preferences are not null</returns>
        public bool TryGetCachedPreferences(NetUserId userId,
            [NotNullWhen(true)] out PlayerPreferences? playerPreferences)
        {
            if (_cachedPlayerPrefs.TryGetValue(userId, out var prefs))
            {
                playerPreferences = prefs.Prefs;
                return prefs.Prefs != null;
            }

            playerPreferences = null;
            return false;
        }

        /// <summary>
        /// Retrieves preferences for the given username from storage.
        /// </summary>
        // Arcane-Start: Validate current permissions without modifying the saved selection
        public HumanoidCharacterProfile GetValidatedSelectedCharacter(ICommonSession session)
        {
            return GetPreferences(session.UserId).SelectedCharacter.Validated(session, _dependencies, SponsorPrototypes.Get(session, _dependencies));
        }
        // Arcane-End

        public PlayerPreferences GetPreferences(NetUserId userId)
        {
            var prefs = _cachedPlayerPrefs[userId].Prefs;
            if (prefs == null)
            {
                throw new InvalidOperationException("Preferences for this player have not loaded yet.");
            }

            return prefs;
        }

        /// <summary>
        /// Retrieves preferences for the given username from storage or returns null.
        /// </summary>
        public PlayerPreferences? GetPreferencesOrNull(NetUserId? userId)
        {
            if (userId == null)
                return null;

            if (_cachedPlayerPrefs.TryGetValue(userId.Value, out var pref))
                return pref.Prefs;
            return null;
        }

        // Arcane-Edit-Start: use the versioned profile read on the normal login path.
        private async Task<ProfileEditingData> GetOrCreateProfileEditingAsync(NetUserId userId, CancellationToken cancel)
        {
            if (await _db.GetProfileEditingDataAsync(userId, cancel) is { } editing)
                return editing;

            // The player has no characters, so the Company assigns them one.
            var speciesToBlacklist =
                new HashSet<string>(_cfg.GetCVar(CCVars.ICNewAccountSpeciesBlacklist).Split(","));
            var profile = HumanoidCharacterProfile.Random(speciesToBlacklist).WithJobFromCvar(_cfg);
            await _db.InitPrefsAsync(userId, profile, cancel);

            return await _db.GetProfileEditingDataAsync(userId, cancel)
                ?? throw new InvalidOperationException("New preferences are missing after initialization.");
        }
        // Arcane-Edit-End

        private PlayerPreferences SanitizePreferences(ICommonSession session, PlayerPreferences prefs, IDependencyCollection collection)
        {
            // Clean up preferences in case of changes to the game,
            // such as removed jobs still being selected.

            var sponsorPrototypes = SponsorPrototypes.Get(session, collection); // Arcane

            return new PlayerPreferences(prefs.Characters.Select(p =>
            {
                return new KeyValuePair<int, HumanoidCharacterProfile>(p.Key, p.Value.Validated(session, collection, sponsorPrototypes)); // Arcane-Edit: added sponsorPrototypes
            }), prefs.SelectedCharacterIndex, prefs.AdminOOCColor, prefs.ConstructionFavorites);
        }

        public IEnumerable<KeyValuePair<NetUserId, HumanoidCharacterProfile>> GetSelectedProfilesForPlayers(
            List<NetUserId> usernames)
        {
            return usernames
                .Select(p => (_cachedPlayerPrefs[p].Prefs, p))
                .Where(p => p.Prefs != null)
                .Select(p => new KeyValuePair<NetUserId, HumanoidCharacterProfile>(p.p, p.Prefs!.SelectedCharacter));
        }

        internal static bool ShouldStorePrefs(LoginType loginType)
        {
            return loginType.HasStaticUserId();
        }

        private sealed class PlayerPrefData
        {
            public bool PrefsLoaded;
            public PlayerPreferences? Prefs;
            // Arcane-Start
            public IReadOnlyDictionary<int, Profile> StoredProfiles = new Dictionary<int, Profile>();
            public IReadOnlyDictionary<int, string> StoredVersions = new Dictionary<int, string>();
            public readonly Dictionary<Guid, ProfileSaveSnapshot> Baselines = new();
            public Dictionary<int, Guid> CurrentTokens = new();
            public readonly HashSet<Guid> ConsumedSaveTokens = new();
            public readonly SemaphoreSlim SaveLock = new(1, 1);
            // Arcane-End
        }

        void IPostInjectInit.PostInject()
        {
            _userDb.AddOnLoadPlayer(LoadData);
            _userDb.AddOnFinishLoad(FinishLoad);
            _userDb.AddOnPlayerDisconnect(OnClientDisconnected);
        }
    }
}
