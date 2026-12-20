"""Small builders for the rover scenarios written by make-batch-c.py (docs/game-tests.md). Each returns harness steps."""


def call(method, params=None, save=None, timeout=None, optional=False):
    s = {"call": method}
    if params is not None:
        s["params"] = params
    if timeout:
        s["timeoutMs"] = timeout
    if save:
        s["save"] = save
    if optional:
        s["optional"] = True
    return s


def log(text):
    return {"log": text}


def expect(path, optional=False, **cond):
    s = {"expect": {"path": path}}
    s["expect"].update(cond)
    if optional:
        s["optional"] = True
    return s


def wait(seconds=None, frames=None):
    return call("bridge.wait", {"seconds": seconds} if seconds is not None else {"frames": frames}, timeout=90000)


def shot(name, **kw):
    s = {"shot": name}
    s.update(kw)
    return s


def clean(debug=False):
    """Before and after: no rovers, real time, protected vehicles, debug views as asked."""
    return [call("editor.exit", optional=True), call("bridge.rescan"), call("rover.clear", {"keep": []}),
            call("time.set", {"speed": 1}), call("vehicle.protect", {"enabled": True, "clear": True}),
            call("rover.debugViews", {"on": debug}), call("vehicle.saves", {"refresh": True})]


def finish():
    return [call("time.set", {"speed": 1}), call("rover.clear", {"keep": []}), call("vehicle.protect", {"enabled": False})]


def spawn_rover(save, vid, body="Luna", lat=0.0, lon=26.15, heading=90, control=True, settle=2):
    steps = [call("vehicle.spawn", {"save": save, "id": vid, "replace": True, "clearSite": True}), wait(frames=10),
             call("vehicle.land", {"id": vid, "body": body, "latitude": lat, "longitude": lon}), wait(frames=10),
             call("rover.place", {"id": vid, "body": body, "latitude": lat, "longitude": lon, "heading": heading})]
    if control:
        steps.append(call("vehicle.control", {"id": vid}))
    if settle:
        steps.append(call("rover.course", {"id": vid, "legs": [{"brake": 1, "seconds": settle}]}, timeout=60000))
    return steps


def key(vid, action, state, frames=None):
    p = {"id": vid, "action": action, "state": state}
    if frames:
        p["frames"] = frames
    return call("vehicle.input", p)


def state(vid, save):
    return call("rover.state", {"id": vid}, save=save)
