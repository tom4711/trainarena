# dmgbuild settings: drag-to-Applications layout without Finder automation.
# Invoked from scripts/macos-create-dmg.sh with -D app=... 
import os.path

application = defines.get("app", "publish/osx-universal/TrainArena.app")
appname = os.path.basename(application)

files = [application]
symlinks = {"Applications": "/Applications"}
icon = defines.get("icon", "docs/macos/TrainArena.icns")
badge_icon = icon
background = defines.get("background", "docs/macos/dmg-background.png")

format = "UDZO"
filesystem = "HFS+"

# Window size matches docs/macos/dmg-background.png (660×400).
window_rect = ((200, 120), (660, 400))
default_view = "icon-view"
icon_size = 128
text_size = 12
show_status_bar = False
show_tab_view = False
show_toolbar = False
show_pathbar = False
show_sidebar = False
arrange_by = None

# Centers: app on the left, Applications on the right.
icon_locations = {
    appname: (160, 185),
    "Applications": (500, 185),
}
