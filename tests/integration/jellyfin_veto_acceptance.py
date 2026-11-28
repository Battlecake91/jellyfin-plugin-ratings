#!/usr/bin/env python3
"""Isolated API acceptance against a disposable Jellyfin 10.11.11 container.

Runs only against the CI-created loopback container. Never accepts a remote URL
or a production data directory. All users and media are synthetic.
"""
import datetime as dt
import json
import os
import pathlib
import time
import urllib.error
import urllib.parse
import urllib.request

BASE = "http://127.0.0.1:18096"
AUTH = 'MediaBrowser Client="Ratings acceptance", Device="CI", DeviceId="ratings-ci", Version="1.0"'
PASSWORD = "Ratings-Disposable-CI-Only-2026!"
PLUGIN_ID = "a1b2c3d4-e5f6-4a5b-8c9d-0e1f2a3b4c5d"


def api(method, path, token=None, body=None, expected=200):
    headers = {"Authorization": AUTH + (', Token="' + token + '"' if token else "")}
    data = None
    if body is not None:
        headers["Content-Type"] = "application/json"
        data = json.dumps(body).encode()
    req = urllib.request.Request(BASE + path, data=data, headers=headers, method=method)
    try:
        with urllib.request.urlopen(req, timeout=30) as r:
            status, raw = r.status, r.read()
    except urllib.error.HTTPError as e:
        status, raw = e.code, e.read()
    allowed = expected if isinstance(expected, tuple) else (expected,)
    if status not in allowed:
        raise AssertionError(f"{method} {path}: HTTP {status}, expected {allowed}: {raw[:500]!r}")
    if not raw:
        return None
    try:
        return json.loads(raw)
    except json.JSONDecodeError:
        return raw.decode(errors="replace")


def field(obj, key):
    return next((v for k, v in obj.items() if k.lower() == key.lower()), None)


def same_id(a, b):
    return str(a).replace("-", "").lower() == str(b).replace("-", "").lower()


def wait_for(fn, label, seconds=120):
    deadline = time.monotonic() + seconds
    last = None
    while time.monotonic() < deadline:
        try:
            result = fn()
            if result:
                return result
        except (OSError, AssertionError) as e:
            last = e
        time.sleep(2)
    raise AssertionError(f"Timed out: {label}: {last}")


def login(name):
    return api("POST", "/Users/AuthenticateByName",
               body={"Username": name, "Pw": PASSWORD})


def future(days):
    return (dt.datetime.now(dt.timezone.utc) + dt.timedelta(days=days)).isoformat()


def main():
    public = wait_for(lambda: api("GET", "/System/Info/Public"), "server startup")
    assert field(public, "Version") == "10.11.11", public
    assert field(public, "StartupWizardCompleted") is False, "Not a fresh isolated server"

    wait_for(lambda: api("GET", "/Startup/User") is not None, "startup wizard ready", 180)
    api("POST", "/Startup/User", body={"Name": "ratings-ci-admin", "Password": PASSWORD}, expected=(200, 204))
    api("POST", "/Startup/Configuration", body={"UICulture": "en-US", "MetadataCountryCode": "US", "PreferredMetadataLanguage": "en"}, expected=(200, 204))
    api("POST", "/Startup/RemoteAccess", body={"EnableRemoteAccess": False, "EnableAutomaticPortMapping": False}, expected=(200, 204))
    api("POST", "/Startup/Complete", expected=(200, 204))

    admin = field(login("ratings-ci-admin"), "AccessToken")
    assert admin
    viewer_obj = api("POST", "/Users/New", admin, {"Name": "ratings-ci-viewer", "Password": PASSWORD})
    viewer_id = field(viewer_obj, "Id")
    viewer = field(login("ratings-ci-viewer"), "AccessToken")
    assert viewer and viewer_id
    plugins = api("GET", "/Plugins", admin)
    assert any(same_id(field(p, "Id"), PLUGIN_ID) for p in plugins), "Ratings plugin not installed"
    initial = api("GET", "/Ratings/Admin/RemovalSchedules", admin)
    assert field(initial, "ExecutionEnabled") is False, "Physical execution must default off"
    assert field(initial, "Schedules") == [], initial
    print("PASS real plugin loaded; execution defaults off", flush=True)

    options = {"Name": "Synthetic movies", "CollectionType": "movies", "Paths": ["/media"],
               "LibraryOptions": {"EnableRealtimeMonitor": False, "EnableInternetProviders": False,
                                  "MovieMetadataFetcherOrder": [], "MovieMetadataFetchers": [],
                                  "MovieImageFetcherOrder": [], "MovieImageFetchers": []}}
    # VirtualFolders takes name/collectionType/refreshLibrary as query fields and LibraryOptions as body.
    query = urllib.parse.urlencode({"name": options["Name"], "collectionType": "movies", "paths": "/media", "refreshLibrary": "true"})
    api("POST", "/Library/VirtualFolders?" + query, admin, {"LibraryOptions": options["LibraryOptions"]}, expected=(200, 204))
    api("POST", "/Library/Refresh", admin, expected=(200, 204))

    def movie():
        data = api("GET", "/Items?Recursive=true&IncludeItemTypes=Movie", admin)
        return next((i for i in field(data, "Items") or [] if field(i, "Name") == "RatingsSynthetic"), None)

    item = wait_for(movie, "synthetic movie indexed", 180)
    item_id = field(item, "Id")
    route = "/Ratings/Media/" + item_id + "/ScheduleDeletion"
    api("GET", "/Ratings/Vetoes", viewer, expected=403)
    api("GET", "/Ratings/Admin/RemovalSchedules", viewer, expected=403)
    api("POST", route + "?delayDays=1", viewer, expected=403)
    api("GET", "/Ratings/Vetoes", expected=401)
    print("PASS user/admin authorization", flush=True)

    schedule = api("POST", route + "?delayDays=1", admin)
    sid, rev = field(schedule, "Id"), field(schedule, "Revision")
    assert sid and rev == 1
    keep = "/Ratings/KeepRequest/" + item_id
    query = urllib.parse.urlencode({"scheduleId": sid, "revision": rev, "comment": "Synthetic veto"})
    result = api("POST", keep + "?" + query, viewer)
    veto_id = field(result, "VetoId")
    assert field(result, "State") == "Vetoed" and veto_id
    duplicate = api("POST", keep + "?" + query, viewer)
    assert same_id(field(duplicate, "VetoId"), veto_id)
    own = api("GET", "/Ratings/Vetoes/Mine", viewer)
    assert len(own) == 1 and field(own[0], "Comment") == "Synthetic veto"
    assert api("GET", "/Ratings/Vetoes/Mine", admin) == []
    records = api("GET", "/Ratings/Vetoes?status=open", admin)
    assert len(records) == 1 and same_id(field(records[0], "Id"), veto_id)
    scheduled = api("GET", "/Ratings/ScheduledDeletions", viewer)
    assert len(scheduled) == 1 and field(scheduled[0], "State") == "Vetoed"
    api("POST", route + "?delayDays=2", admin, expected=409)
    api("DELETE", route, admin, expected=409)
    api("DELETE", "/Ratings/Admin/Duplicates/" + item_id + "?deleteFile=true", admin, expected=409)
    resolve = "/Ratings/Vetoes/" + veto_id + "/Resolve"
    decision = {"decision": "Postpone", "revision": rev, "newDeleteAt": future(2), "comment": "Later"}
    api("POST", resolve, viewer, decision, expected=403)
    print("PASS veto submission, idempotency, isolation and conflict protection", flush=True)

    state = pathlib.Path(os.environ["RATINGS_CI_STATE"])
    state.write_text(json.dumps({"itemId": item_id, "scheduleId": sid, "revision": rev,
                                 "vetoId": veto_id}), encoding="utf-8")


def after_restart():
    saved = json.loads(pathlib.Path(os.environ["RATINGS_CI_STATE"]).read_text())
    wait_for(lambda: api("GET", "/System/Info/Public"), "restarted server")
    wait_for(lambda: api("GET", "/System/Ping") is not None, "HTTP API ready", 180)
    admin = field(wait_for(lambda: login("ratings-ci-admin"), "administrator login after restart", 180), "AccessToken")
    viewer = field(login("ratings-ci-viewer"), "AccessToken")
    item_id, sid, rev, veto_id = (saved[k] for k in ("itemId", "scheduleId", "revision", "vetoId"))
    assert field(api("GET", "/Ratings/Admin/RemovalSchedules", admin), "ExecutionEnabled") is False
    records = api("GET", "/Ratings/Vetoes?status=open", admin)
    assert len(records) == 1 and same_id(field(records[0], "Id"), veto_id)
    print("PASS veto survives real Jellyfin restart", flush=True)
    resolve = "/Ratings/Vetoes/" + veto_id + "/Resolve"
    for invalid in (future(-1), future(0.25), field(records[0], "OriginalDeleteAt")):
        api("POST", resolve, admin, {"decision": "Postpone", "revision": rev,
                                     "newDeleteAt": invalid}, expected=400)
    assert len(api("GET", "/Ratings/Vetoes?status=open", admin)) == 1
    api("POST", resolve, admin, {"decision": "Postpone", "revision": rev,
                                 "newDeleteAt": future(2), "comment": "Later"})
    api("POST", resolve, admin, {"decision": "Cancel", "revision": rev}, expected=409)
    keep = "/Ratings/KeepRequest/" + item_id
    stale = urllib.parse.urlencode({"scheduleId": sid, "revision": rev})
    api("POST", keep + "?" + stale, viewer, expected=409)
    renewed = api("GET", "/Ratings/ScheduledDeletions", viewer)
    assert len(renewed) == 1 and field(renewed[0], "Revision") == rev + 1
    result = api("POST", keep, viewer)
    second = field(result, "VetoId")
    assert not same_id(second, veto_id)
    api("POST", "/Ratings/Vetoes/" + second + "/Resolve", admin,
        {"decision": "Cancel", "revision": rev + 1})
    assert api("GET", "/Ratings/ScheduledDeletions", viewer) == []
    history = api("GET", "/Ratings/Vetoes/Mine", viewer)
    assert len(history) == 2 and {field(v, "Decision") for v in history} == {"Postpone", "Cancel"}
    print("PASS explicit decisions, stale revision and persistent history", flush=True)


def prepare_physical():
    # This phase only runs in the disposable CI instance, with execution still disabled.
    admin = field(login("ratings-ci-admin"), "AccessToken")
    viewer = field(login("ratings-ci-viewer"), "AccessToken")
    initial = api("GET", "/Ratings/Admin/RemovalSchedules", admin)
    assert field(initial, "ExecutionEnabled") is False
    def indexed():
        items = field(api("GET", "/Items?Recursive=true&IncludeItemTypes=Movie", admin), "Items")
        return items if all(any(name in field(i, "Name") for i in items) for name in ("RatingsProtected", "RatingsDisposable")) else None
    items = wait_for(indexed, "both physical fixtures indexed", 180)
    cases = {}
    for name in ("RatingsProtected", "RatingsDisposable"):
        item = next(i for i in items if name in field(i, "Name"))
        item_id = field(item, "Id")
        schedule = api("POST", "/Ratings/Media/" + item_id + "/ScheduleDeletion?delayDays=1", admin)
        cases[name] = {"itemId": item_id, "scheduleId": field(schedule, "Id")}
        if name == "RatingsProtected":
            result = api("POST", "/Ratings/KeepRequest/" + item_id, viewer)
            assert field(result, "State") == "Vetoed"
    pathlib.Path(os.environ["RATINGS_CI_STATE"]).write_text(json.dumps(cases), encoding="utf-8")
    print("PASS physical test schedules created with worker disabled", flush=True)


def verify_physical():
    cases = json.loads(pathlib.Path(os.environ["RATINGS_CI_STATE"]).read_text())
    admin = field(wait_for(lambda: login("ratings-ci-admin"), "administrator login after restart", 180), "AccessToken")
    def complete():
        state = api("GET", "/Ratings/Admin/RemovalSchedules", admin)
        assert field(state, "ExecutionEnabled") is True
        rows = field(state, "Schedules")
        found = {name: next(r for r in rows if same_id(field(r, "Id"), case["scheduleId"]))
                 for name, case in cases.items()}
        assert field(found["RatingsProtected"], "State") == "Vetoed"
        assert field(found["RatingsDisposable"], "State") != "Failed", found
        return field(found["RatingsDisposable"], "State") == "Deleted"
    wait_for(complete, "scheduled worker deletes only eligible synthetic movie", 240)
    print("PASS worker completed eligible schedule and retained veto", flush=True)


if __name__ == "__main__":
    import sys
    if sys.argv[1:] == ["after-restart"]:
        after_restart()
    elif sys.argv[1:] == ["prepare-physical"]:
        prepare_physical()
    elif sys.argv[1:] == ["verify-physical"]:
        verify_physical()
    elif not sys.argv[1:]:
        main()
    else:
        raise SystemExit("Unsupported arguments")
