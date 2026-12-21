-- Arcane-Start
-- Restore legacy data after the unmodified EF-generated migration operations.
ALTER TABLE profile ADD COLUMN height real NOT NULL DEFAULT 1;
ALTER TABLE profile ADD COLUMN width real NOT NULL DEFAULT 1;
ALTER TABLE player ADD COLUMN last_rolled_antag interval;

UPDATE profile AS target SET
    height = source.height, width = source.width,
    voice = source.voice,
    character_flavor_text = source.character_flavor_text,
    tags_flavor_text = source.tags_flavor_text,
    links_flavor_text = source.links_flavor_text,
    green_flavor_text = source.green_flavor_text,
    yellow_flavor_text = source.yellow_flavor_text,
    red_flavor_text = source.red_flavor_text,
    ooc_flavor_text = source.oocflavor_text,
    nsfw_flavor_text = source.nsfwflavor_text,
    nsfw_ooc_flavor_text = source.nsfwoocflavor_text,
    nsfw_links_flavor_text = source.nsfwlinks_flavor_text,
    nsfw_tags_flavor_text = source.nsfwtags_flavor_text,
    ears_above_hair = source.ears_above_hair,
    custom_species_name = source.custom_species_name,
    hair_gradient_data = source.hair_gradient_data,
    hair_gradient_enabled = source.hair_gradient_enabled -- Open-Space-Edit: hair_gradient_enabled = source.hair_gradient_enabled,
-- Open-Space-Edit-Start
--     erp_preference = source.erp_preference
-- Open-Space-Edit-End
FROM legacy_profile AS source WHERE source.profile_id = target.profile_id;

UPDATE player AS target SET last_rolled_antag = source.last_rolled_antag
FROM legacy_player AS source WHERE source.player_id = target.player_id;

INSERT INTO poll_seen (poll_seen_id, poll_id, player_user_id, seen_at)
SELECT poll_seen_id, poll_id, player_user_id, seen_at FROM legacy_poll_seen;
INSERT INTO achievement_progress (achievement_progress_id, player_user_id, achievement_id, progress, unlocked_at)
SELECT achievement_progress_id, player_user_id, achievement_id, progress, unlocked_at FROM legacy_achievement_progress;
INSERT INTO rmc_discord_account_roles (discord_id, role_id)
SELECT discord_id, role_id FROM legacy_discord_roles
ON CONFLICT (discord_id, role_id) DO NOTHING;
UPDATE rmc_discord_accounts AS target SET roles_updated_at = source.roles_updated_at
FROM legacy_discord_accounts AS source WHERE source.rmc_discord_accounts_id = target.rmc_discord_accounts_id;

SELECT setval(pg_get_serial_sequence('poll_seen', 'poll_seen_id'),
    last_value, is_called) FROM legacy_poll_seen_sequence;
SELECT setval(pg_get_serial_sequence('achievement_progress', 'achievement_progress_id'),
    last_value, is_called) FROM legacy_achievement_sequence;

UPDATE profile AS target SET job_alternate_titles = source.titles::text
FROM (SELECT profile_id, jsonb_object_agg(role_name, alternate_title ORDER BY dbjob_alternate_title_id) AS titles
      FROM dbjob_alternate_title GROUP BY profile_id) AS source
WHERE source.profile_id = target.profile_id;

DO $$
BEGIN
    IF EXISTS (
        SELECT 1 FROM legacy_profile AS source
        LEFT JOIN profile AS target USING (profile_id)
        WHERE target.profile_id IS NULL OR to_jsonb(source) IS DISTINCT FROM (SELECT jsonb_object_agg(key, value)
            FROM jsonb_each(to_jsonb(target)) WHERE key IN (SELECT jsonb_object_keys(to_jsonb(source))))
    ) THEN
        RAISE EXCEPTION 'Transition changed an existing legacy profile field';
    END IF;
    IF EXISTS (
        SELECT poll_seen_id, poll_id, player_user_id, seen_at FROM legacy_poll_seen
        EXCEPT ALL
        SELECT poll_seen_id, poll_id, player_user_id, seen_at FROM poll_seen
    ) OR EXISTS (
        SELECT achievement_progress_id, player_user_id, achievement_id, progress, unlocked_at FROM legacy_achievement_progress
        EXCEPT ALL
        SELECT achievement_progress_id, player_user_id, achievement_id, progress, unlocked_at FROM achievement_progress
    ) OR EXISTS (
        SELECT discord_id, role_id FROM legacy_discord_roles
        EXCEPT ALL
        SELECT discord_id, role_id FROM rmc_discord_account_roles
    ) OR EXISTS (
        SELECT rmc_discord_accounts_id, roles_updated_at FROM legacy_discord_accounts
        EXCEPT ALL
        SELECT rmc_discord_accounts_id, roles_updated_at FROM rmc_discord_accounts
    ) OR EXISTS (
        SELECT player_id, last_rolled_antag FROM legacy_player
        EXCEPT ALL
        SELECT player_id, last_rolled_antag FROM player
    ) THEN
        RAISE EXCEPTION 'Transition failed to restore legacy player, poll, achievement or Discord data';
    END IF;
END $$;
-- Arcane-End
