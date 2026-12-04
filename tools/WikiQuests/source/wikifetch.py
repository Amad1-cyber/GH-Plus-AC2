"""Fetch archived ac2wiki.info pages from the Wayback Machine and save their readable text.

usage: python -I wikifetch.py OUTDIR Title1 Title2 ...   (titles as in the wiki URL, e.g. Isle_of_Tears_Quest)
Each page is saved as OUTDIR/<title>.txt (text of the article body) and OUTDIR/<title>.html (raw).
"""
import html, os, re, sys, time, urllib.request, urllib.parse

out = sys.argv[1]
os.makedirs(out, exist_ok=True)
titles = sys.argv[2:]


def fetch(title):
    url = "https://web.archive.org/web/2023/http://ac2wiki.info/index.php/" + title
    req = urllib.request.Request(url, headers={"User-Agent": "Mozilla/5.0 (compatible; research)"})
    for attempt in range(3):
        try:
            with urllib.request.urlopen(req, timeout=40) as r:
                return r.read().decode("utf-8", "replace")
        except Exception as e:  # noqa
            last = e
            time.sleep(2 + attempt * 3)
    return "ERROR " + str(last)


def body_text(raw):
    m = re.search(r'<div id="bodyContent".*?(?=<div id="catlinks"|<div class="printfooter"|<!-- /bodycontent)', raw, re.S)
    part = m.group(0) if m else raw
    part = re.sub(r"<script.*?</script>|<style.*?</style>", "", part, flags=re.S)
    part = re.sub(r"<(br|/p|/li|/tr|/h\d|/div|/table|/dd|/dt)[^>]*>", "\n", part)
    part = re.sub(r"<[^>]+>", "", part)
    part = html.unescape(part)
    part = re.sub(r"[ \t\xa0]+", " ", part)
    part = re.sub(r"\n\s*\n+", "\n", part)
    return part.strip()


for t in titles:
    raw = fetch(t)
    safe = re.sub(r"[^A-Za-z0-9_.()-]", "_", t)
    with open(os.path.join(out, safe + ".html"), "w", encoding="utf-8") as f:
        f.write(raw)
    txt = body_text(raw) if not raw.startswith("ERROR") else raw
    with open(os.path.join(out, safe + ".txt"), "w", encoding="utf-8") as f:
        f.write(txt)
    print(f"{t}: {len(raw)} bytes html, {len(txt)} chars text")
    time.sleep(1.5)
