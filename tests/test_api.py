"""
Integration tests for the local HTTP API. Standard library only.

Start the app first (`dotnet run`), then:
    python -m unittest discover -s tests -v

Set DYNAMIC_ISLAND_URL to test another port, e.g. http://localhost:5180
"""

import json
import os
import time
import unittest
import urllib.error
import urllib.request

BASE = os.environ.get("DYNAMIC_ISLAND_URL", "http://localhost:5179").rstrip("/")


def request(method, path, body=None, raw=None, headers=None):
    """Returns (status, parsed JSON). `raw` sends the string as-is (for malformed bodies)."""
    data = raw.encode() if raw is not None else json.dumps(body).encode() if body is not None else None
    req = urllib.request.Request(BASE + path, data=data, method=method,
                                 headers={"Content-Type": "application/json; charset=utf-8", **(headers or {})})
    try:
        with urllib.request.urlopen(req, timeout=10) as r:
            return r.status, json.loads(r.read() or b"null")
    except urllib.error.HTTPError as e:
        with e:
            return e.code, json.loads(e.read() or b"null")


def post(path, body=None, raw=None):
    return request("POST", path, body, raw)


def setUpModule():
    try:
        request("GET", "/")
    except urllib.error.URLError as e:
        raise unittest.SkipTest(f"DynamicIsland is not running at {BASE} ({e.reason})")


class HealthTests(unittest.TestCase):
    def test_health(self):
        self.assertEqual(request("GET", "/"), (200, {"ok": True, "app": "DynamicIsland"}))


class NotifyTests(unittest.TestCase):
    def test_minimal(self):
        self.assertEqual(post("/notify", {"title": "Test"}), (200, {"ok": True}))

    def test_all_fields(self):
        status, _ = post("/notify", {"title": "Build passed 🎉", "body": "42 tests", "icon": "🤖",
                                     "color": "#34C759", "duration": 2})
        self.assertEqual(status, 200)

    def test_duration_as_string(self):
        self.assertEqual(post("/notify", {"title": "x", "duration": "2"})[0], 200)

    def test_bad_image_falls_back_to_icon(self):
        status, _ = post("/notify", {"title": "x", "image": "C:/does/not/exist.png", "duration": 1})
        self.assertEqual(status, 200)

    def test_priority(self):
        for body in ({"priority": "high"}, {"priority": "urgent"}, {"priority": 3}, {"important": True},
                     {"priority": "low"}):
            with self.subTest(body=body):
                self.assertEqual(post("/notify", {"title": "x", "duration": 1, **body})[0], 200)


class VisibilityTests(unittest.TestCase):
    def tearDown(self):
        post("/visibility", {"hidden": False})  # never leave the island hidden after a test run

    def test_hide_show_toggle(self):
        self.assertEqual(post("/visibility", {"hidden": True}), (200, {"ok": True}))
        self.assertEqual(post("/visibility", {"hidden": False}), (200, {"ok": True}))
        self.assertEqual(post("/visibility", {})[0], 200)  # toggles

    def test_important_notify_while_hidden(self):
        post("/visibility", {"hidden": True})
        self.assertEqual(post("/notify", {"title": "Important", "duration": 1, "priority": "high"})[0], 200)


class ProgressTests(unittest.TestCase):
    def tearDown(self):
        for pid in ("t-life", "t-values", "default", "t-a", "t-b"):
            post("/progress", {"id": pid, "dismiss": True})

    def test_lifecycle(self):
        self.assertEqual(post("/progress", {"id": "t-life", "title": "Downloading", "body": "file.bin",
                                            "progress": 0})[0], 200)
        for p in (25, 50, 75):
            self.assertEqual(post("/progress", {"id": "t-life", "progress": p})[0], 200)
            time.sleep(0.2)
        self.assertEqual(post("/progress", {"id": "t-life", "progress": 100}), (200, {"ok": True}))

    def test_values_are_accepted(self):
        # Out-of-range values are clamped; numeric strings parse; junk is ignored.
        for value in (-50, 0, 33.3, 100, 250, "60", "abc"):
            with self.subTest(value=value):
                self.assertEqual(post("/progress", {"id": "t-values", "progress": value})[0], 200)

    def test_default_id(self):
        self.assertEqual(post("/progress", {"progress": 10})[0], 200)
        self.assertEqual(post("/progress", {"dismiss": True})[0], 200)

    def test_dismiss_unknown_id(self):
        self.assertEqual(post("/progress", {"id": "never-created", "dismiss": True})[0], 200)

    def test_multiple_ids(self):
        self.assertEqual(post("/progress", {"id": "t-a", "title": "A", "progress": 20})[0], 200)
        self.assertEqual(post("/progress", {"id": "t-b", "title": "B", "progress": 80})[0], 200)

    def test_empty_body(self):
        # An empty body is treated as {} -> id "default", progress 0.
        self.assertEqual(post("/progress", raw="")[0], 200)


# 1x1 PNG, so picture fields can be tested without files or network.
PNG = ("data:image/png;base64,"
       "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=")


class TemplateFieldTests(unittest.TestCase):
    """titleImage, hero, stats, barIcon and progressStyle: accepted on /notify and /progress, bad values ignored."""

    def tearDown(self):
        for pid in ("t-ring", "t-large", "t-bad", "t-stats"):
            post("/progress", {"id": pid, "dismiss": True})

    def test_notify_with_every_new_field(self):
        status, _ = post("/notify", {"title": "Charging", "titleImage": PNG, "hero": PNG, "barIcon": "\uE945",
                                     "progressStyle": "ring", "duration": 1,
                                     "stats": [{"value": "490", "unit": "km", "label": "3h left", "icon": "⚡"},
                                               {"value": 45, "label": "charged", "icon": PNG}]})
        self.assertEqual(status, 200)

    def test_progress_ring(self):
        self.assertEqual(post("/progress", {"id": "t-ring", "title": "Charging", "progress": 45,
                                            "progressStyle": "ring"}), (200, {"ok": True}))
        self.assertEqual(post("/progress", {"id": "t-ring", "progress": 60})[0], 200)  # keeps the ring

    def test_progress_large_layout(self):
        status, _ = post("/progress", {"id": "t-large", "title": "Charging", "image": PNG, "titleImage": PNG,
                                       "hero": PNG, "progress": 45, "barIcon": PNG, "color": "#34C759",
                                       "stats": [{"value": "490", "unit": "km", "label": "3h left"},
                                                 {"value": "45%", "label": "charged"}]})
        self.assertEqual(status, 200)
        self.assertEqual(post("/progress", {"id": "t-large", "progress": 100})[0], 200)

    def test_more_than_two_stats_are_fine(self):
        stats = [{"value": str(i)} for i in range(5)]
        self.assertEqual(post("/progress", {"id": "t-stats", "progress": 10, "stats": stats})[0], 200)

    def test_bad_values_are_ignored(self):
        for body in ({"stats": "490 km"}, {"stats": {"value": "1"}}, {"stats": [1, "x", None, {"unit": "km"}]},
                     {"progressStyle": "donut"}, {"progressStyle": 3}, {"titleImage": 7}, {"hero": False},
                     {"hero": "C:/does/not/exist.png"}, {"barIcon": []}, {"barIcon": "C:/does/not/exist.png"}):
            with self.subTest(body=body):
                self.assertEqual(post("/progress", {"id": "t-bad", "progress": 20, **body})[0], 200)
                self.assertEqual(post("/notify", {"title": "x", "duration": 1, **body})[0], 200)

    def test_long_title(self):
        self.assertEqual(post("/notify", {"title": "A very long title " * 20, "duration": 1})[0], 200)


class TimerTests(unittest.TestCase):
    def test_start_and_cancel(self):
        self.assertEqual(post("/timer", {"seconds": 60})[0], 200)
        self.assertEqual(post("/timer", {"seconds": 0})[0], 200)


class ClaudeTests(unittest.TestCase):
    def test_short_form_events(self):
        for event in ("working", "waiting", "done", "idle"):
            with self.subTest(event=event):
                self.assertEqual(post("/claude", {"event": event, "project": "unittest"})[0], 200)


class ErrorTests(unittest.TestCase):
    def test_invalid_json(self):
        self.assertEqual(post("/progress", raw="{bad"), (400, {"error": "invalid JSON"}))

    def test_unknown_endpoint(self):
        self.assertEqual(post("/nope", {}), (404, {"error": "unknown endpoint"}))

    def test_wrong_method(self):
        self.assertEqual(request("GET", "/progress"), (405, {"error": "use POST"}))


class SecurityTests(unittest.TestCase):
    def test_browser_origin_is_rejected(self):
        # What a web page's fetch(..., {mode: "no-cors"}) looks like: text/plain body plus an Origin header.
        status, _ = request("POST", "/notify", {"title": "from a web page"},
                            headers={"Origin": "https://evil.example", "Content-Type": "text/plain"})
        self.assertEqual(status, 403)

    def test_origin_rejected_on_health_check(self):
        self.assertEqual(request("GET", "/", headers={"Origin": "https://evil.example"})[0], 403)

    def test_oversized_body(self):
        # The server answers 413 without reading the rest, so the client may instead see the connection drop.
        try:
            status, _ = post("/notify", raw='{"title":"' + "x" * (9 * 1024 * 1024) + '"}')
        except (ConnectionError, urllib.error.URLError):
            return
        self.assertEqual(status, 413)


if __name__ == "__main__":
    unittest.main()
