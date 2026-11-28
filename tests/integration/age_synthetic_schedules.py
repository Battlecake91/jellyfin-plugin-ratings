"""Offline fixture preparation, restricted to the GitHub Actions runner's own test directory."""
import datetime as dt
import json
import os
from pathlib import Path
import xml.etree.ElementTree as ET

assert os.environ.get("GITHUB_ACTIONS") == "true"
root = Path(os.environ["RUNNER_TEMP"]) / "ratings-ci"
assert root.is_dir() and not root.is_symlink()
config = root / "config"
cases = json.loads((root.parent / "ratings-ci-state.json").read_text())
assert set(cases) == {"RatingsProtected", "RatingsDisposable"}
ledgers = list(config.rglob("veto_ledger.json"))
assert len(ledgers) == 1, ledgers
ledger = ledgers[0]
data = json.loads(ledger.read_text())
wanted = {case["scheduleId"].lower() for case in cases.values()}
matched = [s for s in data["schedules"] if s["id"].lower() in wanted]
assert len(matched) == 2
assert {s["itemTitle"] for s in matched} == set(cases)
assert {s["state"] for s in matched} == {"Scheduled", "Vetoed"}
assert all(s["state"] in ("Cancelled", "Deleted") for s in data["schedules"] if s not in matched)
past = (dt.datetime.now(dt.timezone.utc) - dt.timedelta(minutes=5)).isoformat()
for s in matched:
    s["deleteAt"] = past
ledger.write_text(json.dumps(data), encoding="utf-8")
configs = list(config.rglob("Jellyfin.Plugin.Ratings.xml"))
assert len(configs) <= 1, configs
if configs:
    path = configs[0]
    tree = ET.parse(path)
else:
    path = config / "plugins" / "configurations" / "Jellyfin.Plugin.Ratings.xml"
    path.parent.mkdir(parents=True, exist_ok=True)
    tree = ET.ElementTree(ET.Element("PluginConfiguration"))
node = tree.getroot().find("EnableScheduledRemovalExecution")
if node is None:
    node = ET.SubElement(tree.getroot(), "EnableScheduledRemovalExecution")
node.text = "true"
tree.write(path, encoding="utf-8", xml_declaration=True)
print("Prepared two overdue synthetic schedules offline; enabled worker only in CI")
