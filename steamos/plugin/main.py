"""The part of Game Atlas that reads the device (#425, #426): what the battery gives while a game runs, its health, and free space.

It only reads, needs no root, and sends nothing anywhere. While no game runs it does nothing at all; while one does, it takes one
reading every 30 seconds, on battery only.
"""
import asyncio
import json
import os
import re
import shutil
import time

import decky

SUPPLIES = "/sys/class/power_supply"
BLOCKS = "/sys/block"
MOUNTS = "/proc/mounts"
EVERY = 30  # seconds
SAVE_AFTER = 10  # readings
KEEP_DAYS = 30
ENOUGH = 30 * 60  # seconds, before a game is listed


def word(*path):
    try:
        with open(os.path.join(*path), encoding="utf-8", errors="replace") as f:
            return f.read().strip()
    except OSError:
        return None


def number(*path):
    try:
        return abs(int(word(*path)))
    except (TypeError, ValueError):
        return None


def supplies():
    """The device's own; a controller's battery is there too, marked as another device's."""
    try:
        names = sorted(os.listdir(SUPPLIES))
    except OSError:
        return []
    all_ = [os.path.join(SUPPLIES, n) for n in names]
    return [s for s in all_ if word(s, "scope") != "Device"]


def batteries():
    return [s for s in supplies() if word(s, "type") == "Battery" and word(s, "present") != "0"]


def drawn():
    """Watts taken from the battery now; None when it isn't known, or on a charger."""
    if any(word(s, "online") not in (None, "0") for s in supplies() if word(s, "type") != "Battery"):
        return None
    total = 0
    for b in batteries():
        if word(b, "status") != "Discharging":
            continue
        micro = number(b, "power_now")
        if not micro:
            amps, volts = number(b, "current_now"), number(b, "voltage_now")
            micro = amps * volts / 1e6 if amps and volts else None
        if micro:
            total += micro / 1e6
    return total if 0.5 < total < 300 else None


def capacity(b, which):
    """Watt-hours; some batteries tell them, others tell ampere-hours."""
    energy = number(b, "energy_" + which)
    if energy:
        return energy / 1e6
    charge, volts = number(b, "charge_" + which), number(b, "voltage_min_design")
    return charge * volts / 1e12 if charge and volts else None


def battery():
    """Only what the device tells: anything else is None."""
    all_ = batteries()
    if not all_:
        return None

    def whole(which):
        parts = [capacity(b, which) for b in all_]
        return sum(parts) if all(parts) else None

    full, design = whole("full"), whole("full_design")
    health = full / design if full and design else None
    if health is None and len(all_) == 1:  # the share is known without the volts
        now, new = number(all_[0], "charge_full"), number(all_[0], "charge_full_design")
        health = now / new if now and new else None
    cycles = max((number(b, "cycle_count") or 0 for b in all_), default=0)
    return {"full": full, "design": design, "health": health, "cycles": cycles or None}


def space(path):
    try:
        disk = shutil.disk_usage(path)
        return {"free": disk.free, "total": disk.total} if disk.total else None
    except OSError:
        return None


def sd_card():
    for line in (word(MOUNTS) or "").splitlines():
        part = line.split()
        disk = re.match(r"/dev/(mmcblk\d+)", part[0]) if len(part) > 1 else None
        # The smallest Steam Deck's own storage has the same kind of name, but another type.
        if disk and word(BLOCKS, disk[1], "device", "type") == "SD":
            return space(re.sub(r"\\([0-7]{3})", lambda m: chr(int(m[1], 8)), part[1]))
    return None


def clocks():
    """The first stands still while the device sleeps, the second doesn't."""
    return time.monotonic(), time.clock_gettime(time.CLOCK_BOOTTIME)


class Recorder:
    def __init__(self):
        self.appid = 0
        self.task = None
        self.days = None  # {day: {appid: [seconds, joules]}}
        self.last = "none yet"

    def file(self):
        return os.path.join(decky.DECKY_PLUGIN_SETTINGS_DIR, "power.json")

    def all(self):
        if self.days is None:
            self.days = {}
            try:
                with open(self.file(), encoding="utf-8") as f:
                    for day, games in json.load(f)["days"].items():
                        self.days[day] = {str(int(g)): [float(s), float(j)] for g, (s, j) in games.items()}
            except FileNotFoundError:
                pass
            except Exception as e:  # damaged: from now on, then
                decky.logger.warning("power.json: %s", e)
        oldest = time.strftime("%Y-%m-%d", time.localtime(time.time() - KEEP_DAYS * 86400))
        self.days = {d: g for d, g in self.days.items() if d > oldest}
        return self.days

    def save(self):
        try:
            os.makedirs(os.path.dirname(self.file()), exist_ok=True)
            with open(self.file() + ".new", "w", encoding="utf-8") as f:
                json.dump({"days": self.all()}, f)
            os.replace(self.file() + ".new", self.file())
        except OSError as e:
            decky.logger.warning("power.json: %s", e)

    def add(self, appid, seconds, watts):
        kept = self.all().setdefault(time.strftime("%Y-%m-%d"), {}).setdefault(str(appid), [0.0, 0.0])
        kept[0] += seconds
        kept[1] += seconds * watts

    async def record(self, appid):
        unsaved = 0
        mono, boot = clocks()
        try:
            while True:
                await asyncio.sleep(EVERY)
                before, (mono, boot) = (mono, boot), clocks()
                awake = mono - before[0]
                asleep = boot - before[1] - awake
                watts = drawn()
                self.last = f"{appid} " + ("just woken" if asleep > 1 else "on a charger, or not told" if watts is None else f"{watts:.1f} W")
                if watts is None or asleep > 1:
                    continue
                self.add(appid, min(awake, 2 * EVERY), watts)
                unsaved += 1
                if unsaved >= SAVE_AFTER:
                    self.save()
                    unsaved = 0
        except Exception as e:
            decky.logger.error("power: %s", e)
        finally:
            if unsaved:
                self.save()

    async def play(self, appid):
        """0: nothing runs."""
        if appid == self.appid and (not appid or (self.task and not self.task.done())):
            return
        await self.stop()
        self.appid = appid
        if appid:
            self.task = asyncio.create_task(self.record(appid))

    async def stop(self):
        self.appid = 0
        task, self.task = self.task, None
        if task:
            task.cancel()
            await asyncio.gather(task, return_exceptions=True)

    def heaviest(self):
        games = {}
        for day in self.all().values():
            for g, (seconds, joules) in day.items():
                was = games.setdefault(g, [0.0, 0.0])
                was[0] += seconds
                was[1] += joules
        listed = [{"appid": int(g), "watts": j / s} for g, (s, j) in games.items() if s >= ENOUGH]
        return sorted(listed, key=lambda g: -g["watts"])


recorder = Recorder()


class Plugin:
    async def playing(self, appid):
        await recorder.play(int(appid or 0))

    async def device(self):
        told = ", ".join(f"{os.path.basename(b)} {word(b, 'status')}: " + " ".join(
            n for n in ("power_now", "current_now", "voltage_now", "voltage_min_design", "energy_full", "energy_full_design", "charge_full",
                        "charge_full_design", "cycle_count") if number(b, n) is not None) for b in batteries())
        return {"games": recorder.heaviest(), "battery": battery(), "internal": space(decky.DECKY_USER_HOME), "sd": sd_card(),
                "report": f"{told or 'no battery'}; last reading {recorder.last}"}

    async def _unload(self):
        await recorder.stop()
