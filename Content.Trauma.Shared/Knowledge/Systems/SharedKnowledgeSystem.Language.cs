// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Body;
using Content.Shared.Chat;
using Content.Trauma.Common.Chat;
using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Common.Language;
using Content.Trauma.Common.Language.Components;
using Content.Trauma.Shared.Language.Components;
using Content.Trauma.Shared.Language.Events;
using Content.Trauma.Shared.Language.Systems;
using Content.Medical.Common.Body; // Arcane

namespace Content.Trauma.Shared.Knowledge.Systems;

public abstract partial class SharedKnowledgeSystem
{
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedChatSystem _chat = default!;
    [Dependency] private EntityQuery<LanguageKnowledgeComponent> _langQuery = default!;

    private void InitializeLanguage()
    {
        SubscribeLocalEvent<LanguageKnowledgeComponent, MapInitEvent>(OnLanguageInit,
            after: [ typeof(InitialBodySystem) ]); // great engine
        SubscribeLocalEvent<LanguageSpeakerComponent, MapInitEvent>(OnSpeakerMapInit,
            after: [ typeof(InitialBodySystem) ]);
        SubscribeLocalEvent<LanguageSpeakerComponent, BodyInitEvent>(OnSpeakerBodyInit); // Arcane
    }

    private void OnLanguageInit(Entity<LanguageKnowledgeComponent> ent, ref MapInitEvent args)
    {
        // to avoid copy pasting the name between each entity
        _meta.SetEntityName(ent.Owner, _language.GetLanguagePrototype(ent.Comp.LanguageId)!.Name);
    }

    [SubscribeLocalEvent]
    private void OnLanguageAdded(Entity<LanguageKnowledgeComponent> ent, ref KnowledgeAddedEvent args)
    {
        var speaker = EnsureComp<LanguageSpeakerComponent>(args.Holder);
        UpdateEntityLanguages((args.Holder, speaker));
    }

    [SubscribeLocalEvent]
    private void OnLanguageRemoved(Entity<LanguageKnowledgeComponent> ent, ref KnowledgeRemovedEvent args)
    {
        if (args.Container.Comp.ActiveLanguage == ent.Owner)
            ChangeLanguage(args.Container, null);

        if (TryComp<LanguageSpeakerComponent>(args.Holder, out var speaker))
            UpdateEntityLanguages((args.Holder, speaker));
    }

    // Arcane-Start: Recompute language lists after applying or removing a chassis's grants.
    private void RefreshBorgLanguages(EntityUid uid)
    {
        if (!TryComp<LanguageSpeakerComponent>(uid, out var speaker))
            return;

        if (GetContainer(uid) != null)
        {
            UpdateEntityLanguages((uid, speaker));
            return;
        }

        speaker.Speaks.Clear();
        speaker.Understands.Clear();
        if (Prototype(uid)?.TryGetComponent<LanguageSpeakerComponent>(out var defaults) == true)
        {
            speaker.Speaks.AddRange(defaults.Speaks);
            speaker.Understands.AddRange(defaults.Understands);
        }
        _language.EnsureValidLanguage((uid, speaker));
        Dirty(uid, speaker);
    }
    // Arcane-End

    /// <summary>
    /// Directly sets the current spoken language.
    /// </summary>
    public void ChangeLanguage(Entity<KnowledgeContainerComponent> ent, EntityUid? unit)
    {
        ent.Comp.ActiveLanguage = unit; // Arcane-Edit: ent.Comp.ActiveLanguage = null; > ent.Comp.ActiveLanguage = unit;
        DirtyField(ent, ent.Comp, nameof(KnowledgeContainerComponent.ActiveLanguage));
    }

    /// <summary>
    /// Get the corresponding knowledge entity prototype for a given language.
    /// </summary>
    public override EntProtoId LanguageUnit(ProtoId<LanguagePrototype> lang)
    {
        var id = $"Language{lang}";
        DebugTools.Assert(ProtoMan.HasIndex<EntityPrototype>(id), $"Language {lang} has no knowledge prototype!");
        return id;
    }

    public void UpdateEntityLanguages(Entity<LanguageSpeakerComponent> ent)
    {
        /* // Arcane-Edit-Start
        if (GetContainer(ent.Owner) is not { } brain)
            return;

        */ // Arcane-Edit-End
        var ev = new DetermineEntityLanguagesEvent();
        if (GetKnowledgeWith<LanguageKnowledgeComponent>(ent.Owner) is { } known) // Arcane-Edit: if (GetKnowledgeWith<LanguageKnowledgeComponent>(brain) is { } known) > if (GetKnowledgeWith<LanguageKnowledgeComponent>(ent.Owner) is { } known)
        {
            foreach (var language in known)
            {
                // Arcane-Edit-Start
                var level = Math.Clamp(language.Comp2.NetLevel, 0, 2);
                if (language.Comp1.Level != level)
                {
                    language.Comp1.Level = level;
                    Dirty(language.Owner, language.Comp1);
                }
                if (level >= 2)
                // Arcane-Edit-End
                    ev.SpokenLanguages.Add(language.Comp1.LanguageId);
                if (level >= 1) // Arcane-Edit: if (language.Comp1.Understands) > if (level >= 1)
                    ev.UnderstoodLanguages.Add(language.Comp1.LanguageId);
            }
        }
        else
        {
            // Fallback for anything that doesn't have a knowledge container like an item.
            foreach (var spoken in ent.Comp.Speaks)
            {
                ev.SpokenLanguages.Add(spoken);
            }
            foreach (var understood in ent.Comp.Understands) // Arcane-Edit: foreach (var understood in ent.Comp.Speaks) > foreach (var understood in ent.Comp.Understands)
            {
                ev.UnderstoodLanguages.Add(understood);
            }
        }

        RaiseLocalEvent(ent, ref ev);

        ent.Comp.Speaks.Clear();
        ent.Comp.Understands.Clear();

        ent.Comp.Speaks.AddRange(ev.SpokenLanguages);
        ent.Comp.Understands.AddRange(ev.UnderstoodLanguages);
        Dirty(ent); // Arcane: The current language may still be valid while the available lists have changed.

        _language.EnsureValidLanguage(ent.AsNullable());

        SpeakerToKnowledge(ent);
    }

    private void SpeakerToKnowledge(Entity<LanguageSpeakerComponent> ent)
    {
        if (GetContainer(ent.Owner) is not { } brain ||
            GetKnowledgeWith<LanguageKnowledgeComponent>(brain) is not { } known)
            return;

        foreach (var language in known)
        {
            if (ent.Comp.CurrentLanguage == language.Comp1.LanguageId)
            {
                ChangeLanguage(brain, language);
                return;
            }
        }

        // If it gets here, this means that there is no language skill that the user is. (i.e. must use a translator.)
        ChangeLanguage(brain, null);
    }

    [SubscribeLocalEvent]
    private void OnLanguageAdd(Entity<LanguageSpeakerComponent> ent, ref AddLanguageEvent args)
    {
        if (GetContainer(ent.Owner) is not { } brain)
            return;

        args.Handled = true;

        // We add the intrinsically known languages first so other systems can manipulate them easily
        EnsureKnowledge(brain, LanguageUnit(args.Language), args.AddSpoken ? 2 : 1); // Arcane-Edit: EnsureKnowledge(brain, LanguageUnit(args.Language), 100); > EnsureKnowledge(brain, LanguageUnit(args.Language), args.AddSpoken ? 2 : 1);

        UpdateEntityLanguages(ent);
    }

    [SubscribeLocalEvent]
    private void OnLanguageRemove(Entity<LanguageSpeakerComponent> ent, ref RemoveLanguageEvent args)
    {
        var id = LanguageUnit(args.Language);
        if (GetContainer(ent.Owner) is not { } brain ||
            GetKnowledge(brain, id) is not { } unit)
            return;

        args.Handled = true;

        /* // Arcane-Edit-Start
        var langComp = _langQuery.Comp(unit);
        */ // Arcane-Edit-End
        if (args.RemoveSpoken && args.RemoveUnderstood)
        {
            RemoveKnowledge(brain, id);
        }
        else
        {
            // Arcane-Edit-Start
            unit.Comp.LearnedLevel = args.RemoveUnderstood ? 0 : Math.Min(unit.Comp.LearnedLevel, 1);
            Dirty(unit);
            // Arcane-Edit-End
        }

        UpdateEntityLanguages(ent);
    }

    [SubscribeLocalEvent]
    private void OnLanguageUpdate(Entity<LanguageSpeakerComponent> ent, ref UpdateLanguageEvent args)
    {
        UpdateEntityLanguages(ent);
    }

    // Arcane-Start
    private void OnSpeakerBodyInit(Entity<LanguageSpeakerComponent> ent, ref BodyInitEvent args)
    {
        InitSpeakerLanguages(ent);
    }

    private void OnSpeakerMapInit(Entity<LanguageSpeakerComponent> ent, ref MapInitEvent args)
    {
        InitSpeakerLanguages(ent);
    }
    // Arcane-End

    private void InitSpeakerLanguages(Entity<LanguageSpeakerComponent> ent) // Arcane-Edit: OnSpeakerMapInit > InitSpeakerLanguages helper
    {
        // always start with spoken language regardless of knowledge
        _language.EnsureValidLanguage(ent.AsNullable());
        if (GetContainer(ent.Owner) is not { } brain)
        {
            // just use mob yml languages
            return;
        }

        // Arcane-Start
        // The speaker lists also contain temporary translator languages after initialization.
        // Only prototype defaults are native knowledge; later additions use AddLanguageEvent.
        var defaults = Prototype(ent)?.TryGetComponent<LanguageSpeakerComponent>(out var native) == true ? native : ent.Comp;
        // Arcane-End
        var allLanguages = new List<(ProtoId<LanguagePrototype>, bool)>();
        foreach (var id in defaults.Speaks) // Arcane-Edit: foreach (var id in ent.Comp.Speaks) > foreach (var id in defaults.Speaks)
        {
            allLanguages.Add((id, true));
        }
        // don't add duplicates when you both speak and understand a language
        foreach (var id in defaults.Understands) // Arcane-Edit: foreach (var id in ent.Comp.Understands) > foreach (var id in defaults.Understands)
        {
            if (!defaults.Speaks.Contains(id)) // Arcane-Edit: if (!ent.Comp.Speaks.Contains(id)) > if (!defaults.Speaks.Contains(id))
                allLanguages.Add((id, false));
        }

        foreach (var (lang, speaks) in allLanguages)
        {
            if (GetKnowledge(brain, LanguageUnit(lang)) is { } existing)
                continue;

            // Add if you don't know shit.
            if (EnsureKnowledge(brain, LanguageUnit(lang), speaks ? 2 : 1) is not { } unit) // Arcane-Edit: if (EnsureKnowledge(brain, LanguageUnit(lang), 100) is not { } unit) > if (EnsureKnowledge(brain, LanguageUnit(lang), speaks ? 2 : 1) is not { } unit)
            {
                Log.Error($"Failed to add language knowledge {lang} to {ToPrettyString(ent)}!");
                continue;
            }


        }

        UpdateEntityLanguages(ent);
    }

    [SubscribeLocalEvent]
    private void OnLanguageHeard(Entity<KnowledgeHolderComponent> ent, ref ChatMessageOverrideInVoiceRangeEvent args)
    {
        if (args.Source == ent.Owner)
            return; // Same person, no need.

        if (GetContainer(ent.Owner) is not { } brain)
            return;
        /* // Arcane-Edit-Start
        var languageId = LanguageUnit(args.Language);
        */ // Arcane-Edit-End

        // Try obfuscate speech if can't listen well.
        if (_language.CanUnderstand(ent.Owner, args.Language)) // Arcane-Edit
            return;

        // Use Obfuscate logic through language system.
        var languageProto = ProtoMan.Index(args.Language);
        args.Message = _language.ObfuscateSpeech(args.Message, languageProto, ent.Owner);
        if (args.Speech is { } speech)
            args.WrappedMessage = _chat.WrapPublicMessage(args.Source, args.Name, args.Message, speech, languageProto, args.Color);
    }
}
