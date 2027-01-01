#!/bin/sh
# Helper script used to check and update engine dependencies
# This should not be called manually

command -v curl >/dev/null 2>&1 || command -v wget > /dev/null 2>&1 || { echo >&2 "The OpenRA mod SDK requires curl or wget."; exit 1; }
# A Windows app execution alias can exist without a working interpreter.
can_run_python3() {
	python_major=$("$1" -c 'import sys; sys.stdout.write(str(sys.version_info[0]))' 2>/dev/null) &&
		[ "$python_major" = 3 ]
}

if can_run_python3 python3; then
	PYTHON="python3"
elif can_run_python3 python; then
	PYTHON="python"
else
	echo >&2 "The OpenRA mod SDK requires Python 3."
	exit 1
fi

require_variables() {
	missing=""
	for i in "$@"; do
		eval check="\$$i"
		[ -z "${check}" ] && missing="${missing}   ${i}\n"
	done
	if [ -n "${missing}" ]; then
		printf 'Required mod.config variables are missing:\n%bRepair your mod.config (or user.config) and try again.\n' "${missing}"
		exit 1
	fi
}

TEMPLATE_LAUNCHER=$(${PYTHON} -c "import os; print(os.path.realpath('$0'))")
TEMPLATE_ROOT=$(dirname "${TEMPLATE_LAUNCHER}")

# shellcheck source=mod.config
. "${TEMPLATE_ROOT}/mod.config"

if [ -f "${TEMPLATE_ROOT}/user.config" ]; then
	# shellcheck source=user.config
	. "${TEMPLATE_ROOT}/user.config"
fi

require_variables "MOD_ID" "ENGINE_VERSION" "ENGINE_DIRECTORY"

# Windows PowerShell writes VERSION as UTF-16 with a BOM. Ignore only the
# encoding marker and one line ending, and stop before replacing an unreadable engine.
CURRENT_ENGINE_VERSION=$("${PYTHON}" -c '
import codecs, pathlib, sys
path = pathlib.Path(sys.argv[1])
try:
    data = path.read_bytes()
except FileNotFoundError:
    if path.is_symlink():
        raise
    sys.exit(0)
encoding = "utf-16" if data.startswith((codecs.BOM_UTF16_LE, codecs.BOM_UTF16_BE)) else "utf-8-sig"
version = data.decode(encoding)
if version.endswith("\n"):
    version = version[:-2] if version.endswith("\r\n") else version[:-1]
if not version or any(c in version for c in "\r\n\0"):
    sys.exit("Invalid engine VERSION file")
sys.stdout.buffer.write(version.encode("utf-8"))
' "${ENGINE_DIRECTORY}/VERSION") || exit 3

apply_engine_ui_patches() {
	engine_patch_dir="--directory=$1"
	for patch in openra-campaign-settings-ui.patch openra-singleplayer-messages.patch openra-ru-ui-polish.patch \
		openra-high-resolution-world-rendering.patch openra-sprite-texture-scale.patch openra-language-settings.patch \
		openra-local-campaign-ack-drain.patch openra-key-event-modifiers.patch openra-notification-bounds.patch openra-window-parent.patch openra-load-save-filters.patch openra-skirmish-lobby-locale.patch openra-save-preview-locale.patch openra-save-labels.patch openra-save-timing.patch openra-save-filter-combination.patch openra-replay-player-match.patch openra-convoy-wait.patch openra-assault-assembly.patch openra-assault-resume.patch openra-hunt-save.patch openra-hold-contact.patch openra-hold-order.patch openra-campaign-menu.patch openra-campaign-menu-aliases.patch openra-campaign-menu-active-stage.patch openra-verify-solo-replay.patch openra-solo-replay-outcome.patch openra-record-solo-orders.patch openra-record-solo-checksums.patch openra-solo-replay-tail.patch; do
		set -- "$engine_patch_dir"
		# Existing Windows checkouts may still have CRLF copies of these patches.
		if [ "$patch" = openra-high-resolution-world-rendering.patch ] || [ "$patch" = openra-key-event-modifiers.patch ]; then
			set -- "$@" --ignore-space-change
		fi
		patch_path="${TEMPLATE_ROOT}/tools/patches/${patch}"
		git apply "$@" --reverse --check --quiet "$patch_path" && continue
		# Check both patches in one input so Git can reverse the overlapping launcher edits in memory.
		if [ "$patch" = openra-campaign-settings-ui.patch ] &&
			cat "$patch_path" "${TEMPLATE_ROOT}/tools/patches/openra-language-settings.patch" |
				git apply "$@" --ignore-space-change --reverse --check --quiet; then
			continue
		fi
		# Reverse the overlapping menu edits together, including earlier versions of the chain.
		menu_patch="${TEMPLATE_ROOT}/tools/patches/openra-campaign-menu.patch"
		aliases_patch="${TEMPLATE_ROOT}/tools/patches/openra-campaign-menu-aliases.patch"
		active_patch="${TEMPLATE_ROOT}/tools/patches/openra-campaign-menu-active-stage.patch"
		if [ "$patch" = openra-ru-ui-polish.patch ]; then
			cat "$patch_path" "$menu_patch" | git apply "$@" --reverse --check --quiet && continue
			cat "$patch_path" "$menu_patch" "$aliases_patch" | git apply "$@" --reverse --check --quiet && continue
			cat "$patch_path" "$menu_patch" "$aliases_patch" "$active_patch" | git apply "$@" --reverse --check --quiet && continue
		elif [ "$patch_path" = "$menu_patch" ]; then
			cat "$menu_patch" "$aliases_patch" | git apply "$@" --reverse --check --quiet && continue
			cat "$menu_patch" "$aliases_patch" "$active_patch" | git apply "$@" --reverse --check --quiet && continue
		fi
		if [ "$patch" = openra-verify-solo-replay.patch ] &&
			cat "$patch_path" "$TEMPLATE_ROOT/tools/patches/openra-solo-replay-outcome.patch" |
				git apply "$@" --reverse --check --quiet; then
			continue
		fi
		if [ "$patch" = openra-verify-solo-replay.patch ] &&
			cat "$patch_path" "$TEMPLATE_ROOT/tools/patches/openra-solo-replay-outcome.patch" \
				"$TEMPLATE_ROOT/tools/patches/openra-solo-replay-tail.patch" |
				git apply "$@" --reverse --check --quiet; then
			continue
		fi
		# Check both patches in one input so Git can reverse the overlapping save label edits in memory.
		if [ "$patch" = openra-save-preview-locale.patch ] &&
			cat "$patch_path" "${TEMPLATE_ROOT}/tools/patches/openra-save-labels.patch" |
				git apply "$@" --reverse --check --quiet; then
			continue
		fi
		git apply "$@" "$patch_path" || exit 3
	done
}

if [ -f "${ENGINE_DIRECTORY}/VERSION" ] && [ "${CURRENT_ENGINE_VERSION}" = "${ENGINE_VERSION}" ]; then
	apply_engine_ui_patches "${ENGINE_DIRECTORY}"
	exit 0
fi

if [ "${AUTOMATIC_ENGINE_MANAGEMENT}" = "True" ]; then
	require_variables "ENGINE_BASE_VERSION" "ENGINE_ARCHIVE_SHA256" "AUTOMATIC_ENGINE_SOURCE" "AUTOMATIC_ENGINE_EXTRACT_DIRECTORY" "AUTOMATIC_ENGINE_TEMP_ARCHIVE_NAME"

	echo "OpenRA engine version ${ENGINE_VERSION} is required."

	if [ -d "${ENGINE_DIRECTORY}" ]; then
		if [ "${CURRENT_ENGINE_VERSION}" != "" ]; then
			echo "Deleting engine version ${CURRENT_ENGINE_VERSION}."
		else
			echo "Deleting existing engine (unknown version)."
		fi

		rm -rf "${ENGINE_DIRECTORY}"
	fi

	echo "Downloading engine..."
	mkdir -p "${AUTOMATIC_ENGINE_EXTRACT_DIRECTORY}" || exit 3
	archive="${AUTOMATIC_ENGINE_EXTRACT_DIRECTORY}/${AUTOMATIC_ENGINE_TEMP_ARCHIVE_NAME}"
	if command -v curl > /dev/null 2>&1; then
		curl -fsSL -o "${archive}" "${AUTOMATIC_ENGINE_SOURCE}" || exit 3
	else
		wget -cq "${AUTOMATIC_ENGINE_SOURCE}" -O "${archive}" || exit 3
	fi

	if ! ${PYTHON} -c 'import hashlib, sys; sys.exit(hashlib.sha256(open(sys.argv[1], "rb").read()).hexdigest() != sys.argv[2])' "${archive}" "${ENGINE_ARCHIVE_SHA256}"; then
		echo >&2 "Downloaded OpenRA archive does not match engine base ${ENGINE_BASE_VERSION}."
		exit 3
	fi
	extracted="${AUTOMATIC_ENGINE_EXTRACT_DIRECTORY}/OpenRA-${ENGINE_BASE_VERSION}"
	rm -rf "${extracted}"
	unzip -qq -d "${AUTOMATIC_ENGINE_EXTRACT_DIRECTORY}" "${archive}" || exit 3
	git apply --directory="${extracted}" "${TEMPLATE_ROOT}/packaging/mp3sharp/openra-1.0.5-opw7.1.patch" || exit 3
	git apply --unidiff-zero --directory="${extracted}" "${TEMPLATE_ROOT}/packaging/eluant/openra-1.0.23-opw6.697.patch" || exit 3
	apply_engine_ui_patches "${extracted}"
	mv "${extracted}" "${ENGINE_DIRECTORY}" || exit 3
	rm "${archive}"
	rmdir "${AUTOMATIC_ENGINE_EXTRACT_DIRECTORY}"

	# HACK: Remove bogus lint check that the Example mod can't possibly pass
	# because to do so it would need to define a lot of excess things surrounding resources.
	rm "${ENGINE_DIRECTORY}/OpenRA.Mods.Common/Lint/CheckFluentReferences.cs"

	echo "Compiling engine..."
	cd "${ENGINE_DIRECTORY}" || exit 1
	make version VERSION="${ENGINE_VERSION}"
	exit 0
fi

echo "Automatic engine management is disabled."
echo "Please manually update the engine to version ${ENGINE_VERSION}."
exit 1

