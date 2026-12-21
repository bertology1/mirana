// #356: keeps calls to IGDB under its limits: about 4 starts a second and never more than 8 open at once.
// Per Worker instance; the KV cache keeps the total low across instances.

export class Limiter {
  constructor({ perSecond = 4, open = 8, now = () => Date.now(), sleep = ms => new Promise(r => setTimeout(r, ms)) } = {}) {
    this.perSecond = perSecond;
    this.open = open;
    this.now = now;
    this.sleep = sleep;
    this.starts = [];
    this.running = 0;
  }

  /** Runs fn when there is room, and returns its result. */
  async run(fn) {
    for (;;) {
      const t = this.now();
      this.starts = this.starts.filter(s => t - s < 1000);
      if (this.running < this.open && this.starts.length < this.perSecond) break;
      const wait = this.starts.length >= this.perSecond ? 1000 - (t - this.starts[0]) + 1 : 25;
      await this.sleep(Math.max(1, wait));
    }
    this.starts.push(this.now());
    this.running++;
    try {
      return await fn();
    } finally {
      this.running--;
    }
  }
}
