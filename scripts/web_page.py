"""Make Unity's web page behave like a phone game: whole screen, sideways, no scrolling or zooming."""
import sys

HEAD = """<meta name="viewport" content="width=device-width,initial-scale=1,maximum-scale=1,user-scalable=no,viewport-fit=cover">
<meta name="apple-mobile-web-app-capable" content="yes">
<meta name="mobile-web-app-capable" content="yes">
<meta name="apple-mobile-web-app-status-bar-style" content="black-translucent">
<style>
html,body{margin:0;padding:0;height:100%;overflow:hidden;background:#05070a;touch-action:none;overscroll-behavior:none;-webkit-user-select:none;user-select:none;-webkit-touch-callout:none;-webkit-tap-highlight-color:transparent}
#unity-container{position:fixed!important;left:0!important;top:0!important;width:100%!important;height:100%!important;transform:none!important}
#unity-fullscreen-container,#unity-canvas{width:100%!important;height:100%!important}
#unity-footer{display:none!important}
</style></head>"""

SCRIPT = """<script>
// On a phone the first tap takes the whole screen and holds it sideways, where the browser allows.
if (/iPhone|iPad|iPod|Android/i.test(navigator.userAgent)) {
  document.addEventListener("touchend", function () {
    var root = document.documentElement;
    if (document.fullscreenElement || !root.requestFullscreen) return;
    root.requestFullscreen({ navigationUI: "hide" })
      .then(function () { return screen.orientation.lock("landscape"); })
      .catch(function () {});
  });
}
document.addEventListener("contextmenu", function (e) { e.preventDefault(); });
</script>
</body>"""

# Phones have very dense screens; drawing every dot makes the game crawl.
SPEED = "        config.devicePixelRatio = Math.min(window.devicePixelRatio || 1, 1.5);\n"

path = sys.argv[1]
page = open(path).read()
marker = "        // config.devicePixelRatio = 1;\n"
for old, new in (("</head>", HEAD), ("</body>", SCRIPT), (marker, marker + SPEED)):
    if old not in page:
        sys.exit("web page template changed: " + old.strip())
    page = page.replace(old, new, 1)
open(path, "w").write(page)
