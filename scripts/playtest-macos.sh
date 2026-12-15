#!/bin/bash
set -euo pipefail

repo_dir=$(cd "$(dirname "$0")/.." && pwd -P)
default_game_dir="$HOME/Library/Application Support/Steam/steamapps/common/Stardew Valley/Contents/MacOS"
game_dir=${STARDEW_GAME_PATH:-$default_game_dir}
if [[ ! -x "$game_dir/StardewModdingAPI" ]]; then
    printf 'SMAPI executable missing from %s\n' "$game_dir" >&2
    exit 1
fi
game_dir=$(cd "$game_dir" && pwd -P)

playtest_dir="$repo_dir/bin/playtest"
config_dir="$playtest_dir/config"
mods_dir="$playtest_dir/Mods"
mkdir -p "$config_dir" "$mods_dir/CommerceMod" "$mods_dir/CommerceModMaps/assets"

for pack in ConsoleCommands ContentPatcher; do
    if [[ ! -f "$game_dir/Mods/$pack/manifest.json" ]]; then
        printf '%s is missing from %s/Mods\n' "$pack" "$game_dir" >&2
        exit 1
    fi
    ditto "$game_dir/Mods/$pack" "$mods_dir/$pack"
done

dotnet build "$repo_dir/src/CommerceMod/CommerceMod.csproj" -p:GamePath="$game_dir"
cp "$repo_dir/src/CommerceMod/manifest.json" \
    "$repo_dir/src/CommerceMod/bin/Debug/net6.0/CommerceMod.dll" "$mods_dir/CommerceMod/"
ditto "$repo_dir/src/CommerceMod/i18n" "$mods_dir/CommerceMod/i18n"

map_pack="$repo_dir/src/CommerceMod.ContentPack"
cp "$map_pack/manifest.json" "$map_pack/content.json" "$mods_dir/CommerceModMaps/"
cp "$map_pack"/assets/*.json "$map_pack"/assets/*.tmx "$map_pack"/assets/*.png "$mods_dir/CommerceModMaps/assets/"
ditto "$map_pack/i18n" "$mods_dir/CommerceModMaps/i18n"

printf 'Playtest saves: %s/StardewValley/Saves\n' "$config_dir"
cd "$game_dir"
export XDG_CONFIG_HOME="$config_dir"
exec ./StardewModdingAPI --mods-path "$mods_dir"
