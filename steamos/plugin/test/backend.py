"""main.py with a made-up device: python3 test/backend.py (npm test runs it too)."""
import asyncio
import json
import os
import sys
import tempfile
import time
import types
import unittest

root = tempfile.mkdtemp()
import logging
sys.modules["decky"] = types.SimpleNamespace(DECKY_PLUGIN_SETTINGS_DIR=os.path.join(root, "settings"), DECKY_USER_HOME=root, logger=logging.getLogger("t"))
logging.disable(logging.CRITICAL)
sys.dont_write_bytecode = True
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
import main

DECK = {"type": "Battery", "present": 1, "status": "Discharging", "current_now": 2000000, "voltage_now": 8000000, "voltage_min_design": 7700000,
        "charge_full": 4675000, "charge_full_design": 5195000, "cycle_count": 112}
CHARGER = {"type": "Mains", "online": 0}
PAD = {"type": "Battery", "scope": "Device", "status": "Discharging", "power_now": 90000000}


class Case(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.mkdtemp()
        main.SUPPLIES = os.path.join(self.dir, "supplies")
        main.BLOCKS = os.path.join(self.dir, "block")
        main.MOUNTS = os.path.join(self.dir, "mounts")
        main.recorder = main.Recorder()
        if os.path.exists(main.recorder.file()):
            os.remove(main.recorder.file())

    def write(self, path, text):
        path = os.path.join(self.dir, path)
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "w") as f:
            f.write(f"{text}\n")

    def device(self, **supplies):
        for name, values in supplies.items():
            for k, v in values.items():
                self.write(f"supplies/{name}/{k}", v)

    def test_figures(self):
        self.device(BAT1=DECK, ACAD=CHARGER, pad=PAD)
        self.assertAlmostEqual(main.drawn(), 16)
        b = main.battery()
        self.assertAlmostEqual(b["full"], 36, 1)
        self.assertAlmostEqual(b["design"], 40, 1)
        self.assertAlmostEqual(b["health"], 0.9, 2)
        self.assertEqual(b["cycles"], 112)

    def test_watts_told_outright(self):
        self.device(BAT0={"type": "Battery", "status": "Discharging", "power_now": -24000000, "energy_full": 75000000, "energy_full_design": 80000000})
        self.assertAlmostEqual(main.drawn(), 24)
        self.assertEqual(main.battery(), {"full": 75, "design": 80, "health": 0.9375, "cycles": None})

    def test_only_on_battery(self):
        self.device(BAT1=DECK, ACAD={"type": "Mains", "online": 1})
        self.assertIsNone(main.drawn())
        self.device(BAT1={"status": "Charging"}, ACAD={"online": 0})
        self.assertIsNone(main.drawn())

    def test_nothing_made_up(self):
        self.assertIsNone(main.battery())
        self.assertIsNone(main.drawn())
        self.device(BAT1={"type": "Battery", "status": "Discharging", "cycle_count": 0, "charge_full": 9, "charge_full_design": 10, "current_now": 0, "voltage_now": 8000000})
        self.assertEqual(main.battery(), {"full": None, "design": None, "health": 0.9, "cycles": None})
        self.assertIsNone(main.drawn())

    def test_sd_card(self):
        os.makedirs(os.path.join(self.dir, "my card"))
        self.write("mounts", f"/dev/mmcblk0p8 /home ext4 rw 0 0\n/dev/sda1 {self.dir} ext4 rw 0 0")
        self.write("block/mmcblk0/device/type", "MMC")
        self.assertIsNone(main.sd_card())
        self.write("mounts", f"/dev/mmcblk0p8 /home ext4 rw 0 0\n/dev/mmcblk1p1 {self.dir}/my\\040card ext4 rw 0 0")
        self.write("block/mmcblk1/device/type", "SD")
        self.assertGreater(main.sd_card()["total"], 0)

    def record(self, steps, saves=10):
        """steps: seconds awake and asleep between the readings."""
        self.device(BAT1=DECK, ACAD=CHARGER)
        now = [0.0, 0.0]
        left = list(steps)
        sleep, clocks, every = asyncio.sleep, main.clocks, main.SAVE_AFTER

        async def pass_(_):
            if not left:
                await sleep(3600)
            awake, asleep = left.pop(0)
            now[0] += awake
            now[1] += awake + asleep
            await sleep(0)

        async def go():
            plugin = main.Plugin()
            await plugin.playing(7)
            await plugin.playing(7)  # told twice
            while left:
                await sleep(0)
            await sleep(0.01)
            await plugin.playing(0)
        main.clocks, main.SAVE_AFTER = (lambda: tuple(now)), saves
        main.asyncio = types.SimpleNamespace(**{k: getattr(asyncio, k) for k in ("create_task", "gather")}, sleep=pass_)
        try:
            asyncio.run(go())
        finally:
            main.clocks, main.SAVE_AFTER, main.asyncio = clocks, every, asyncio

    def test_recorded_without_sleep_and_kept(self):
        self.record([(30, 0)] * 59)
        self.assertEqual(main.recorder.heaviest(), [])  # not half an hour yet
        self.record([(30, 0), (30, 7200), (30, 0)])
        main.recorder = main.Recorder()  # a restart
        self.assertEqual(sum(g["7"][0] for g in main.recorder.all().values()), 61 * 30)
        self.assertEqual([(g["appid"], round(g["watts"])) for g in main.recorder.heaviest()], [(7, 16)])

    def test_last_30_days_heaviest_first(self):
        day = lambda back: time.strftime("%Y-%m-%d", time.localtime(time.time() - back * 86400))
        os.makedirs(os.path.dirname(main.recorder.file()), exist_ok=True)
        with open(main.recorder.file(), "w") as f:
            json.dump({"days": {day(40): {"1": [9000, 900000]}, day(3): {"1": [1800, 18000], "2": [900, 18000]}, day(0): {"2": [900, 18000], "3": [60, 6000]}}}, f)
        self.assertEqual(main.recorder.heaviest(), [{"appid": 2, "watts": 20}, {"appid": 1, "watts": 10}])

    def test_damaged_history(self):
        os.makedirs(os.path.dirname(main.recorder.file()), exist_ok=True)
        with open(main.recorder.file(), "w") as f:
            f.write('{"days": {"2026')
        told = asyncio.run(main.Plugin().device())
        self.assertEqual((told["games"], told["battery"], told["sd"]), ([], None, None))
        self.assertGreater(told["internal"]["free"], 0)
        json.dumps(told)


unittest.main(verbosity=0)
