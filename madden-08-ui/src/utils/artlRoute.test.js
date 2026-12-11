import { test } from 'node:test';
import assert from 'node:assert/strict';
import { artlToRelativePoints } from './artlRoute.js';

const artl = (pts) => {
    const r = { acnt: pts.length };
    pts.forEach(([x, y, sp = 15], i) => {
        const s = String(i + 1).padStart(2, '0');
        Object.assign(r, { [`ax${s}`]: x, [`ay${s}`]: y, [`sp${s}`]: sp, [`ct${s}`]: 0, [`au${s}`]: 0, [`av${s}`]: 0, [`at${s}`]: 0 });
    });
    return r;
};

test('stored positions become relative steps', () => {
    const p = artlToRelativePoints(artl([[0, -20], [-30, -20]]));
    assert.deepEqual(p.map(q => [q.xOffset, q.yOffset]), [[0, -20], [-30, 0]]);
});

test('reads up to 10 points', () => {
    const pts = Array.from({ length: 7 }, (_, i) => [0, -(i + 1) * 5]);
    assert.equal(artlToRelativePoints(artl(pts)).length, 7);
});

test('a skipped empty point still advances the origin', () => {
    // point 2 has no command and sits where point 1 was -> skipped; point 3 measured from point 2
    const p = artlToRelativePoints(artl([[0, -10], [0, -10, 0], [10, -10]]));
    assert.deepEqual(p.map(q => [q.xOffset, q.yOffset]), [[0, -10], [10, 0]]);
});
