/** #434: Steam's tags as small drawings, in the style of the sidebar's. The name of the genre is in the row's heading. */
const SWORD = 'M19 3h2v2L10 16l-2-2zM5 13l6 6M7 17l-4 4';
const DICE = 'M4 4h16v16H4zM8.5 8.5v.1M15.5 8.5v.1M12 12v.1M8.5 15.5v.1M15.5 15.5v.1';
const ROUND = 'M12 3a9 9 0 1 0 0 18a9 9 0 0 0 0-18z';
const DRAWN: Record<number, string> = {
  19: 'M13 2L4 14h6l-1 8 9-12h-6z', // Action
  21: `${ROUND}M15.5 8.5l-2 5-5 2 2-5z`, // Adventure
  122: SWORD, 4231: SWORD, // RPG, Action RPG
  9: 'M7 20h10M8 20l1-8H7V5h2v2h2V5h2v2h2V5h2v7h-2l1 8', // Strategy
  1677: 'M6 3h12M6 21h12M7 3v3l5 6-5 6v3M17 3v3l-5 6 5 6v3', // Turn-Based
  599: 'M5 4v16M12 4v16M19 4v16M3 9h4M10 15h4M17 8h4', // Simulation
  701: `${ROUND}M12 3v18M3 12h18M5.6 5.6c3.5 3.5 3.5 9.3 0 12.8M18.4 5.6c-3.5 3.5-3.5 9.3 0 12.8`, // Sports
  699: 'M5 21V4M5 4h13l-3 4.5 3 4.5H5', // Racing
  1664: 'M4 8h4a2.5 2.5 0 1 1 5 0h4v4a2.5 2.5 0 1 1 0 5v4H4z', // Puzzle
  1667: 'M5 21V11a7 7 0 0 1 14 0v10l-3-2-2 2-2-2-2 2-2-2zM9.5 11v.1M14.5 11v.1', // Horror
  597: `${ROUND}M8.5 14c1.8 2.4 5.2 2.4 7 0M9 9.5v.1M15 9.5v.1`, // Casual
  1625: 'M3 20h5v-5h5v-5h5V5h3', // Platformer
  1743: 'M12 3l7 3v5c0 5-3 8-7 10-4-2-7-5-7-10V6z', // Fighting
  1774: 'M12 5a7 7 0 1 0 0 14a7 7 0 0 0 0-14zM12 2v6M12 16v6M2 12h6M16 12h6', // Shooter
  1716: DICE, 42804: DICE, // Roguelike, Action Roguelike
  1662: 'M12 3c4.500 4.500 6 7.500 6 11a6 6 0 0 1-12 0c0-2.200 1-4.200 2.500-5.500.4 1.700 1.200 2.500 2 2.500C11.200 8.500 11 5.500 12 3z', // Survival
  3799: 'M4 5h16v11h-9l-4 4v-4H4z', // Visual Novel
  3834: 'M3 6l6-2 6 2 6-2v14l-6 2-6-2-6 2zM9 4v14M15 6v14', // Exploration
  1742: 'M12 6C9 4 6 4 3 5v14c3-1 6-1 9 1 3-2 6-2 9-1V5c-3-1-6-1-9 1zM12 6v14', // Story Rich
};
const TAG = 'M20.6 13.4l-7.2 7.2a2 2 0 0 1-2.8 0L3 13V3h10l7.6 7.6a2 2 0 0 1 0 2.8zM7.5 7.5h.01';
export const GenreIcon = ({ tag }: { tag: number }) => (
  <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true"><path d={DRAWN[tag] ?? TAG} /></svg>
);
