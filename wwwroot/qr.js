// Minimal, zero-dependency offline QR Code SVG generator (ISO/IEC 18004 Byte Mode, Versions 1-6, ECC-L)
(function (global) {
    const GF_EXP = new Uint8Array(512);
    const GF_LOG = new Uint8Array(256);
    {
        let x = 1;
        for (let i = 0; i < 255; i++) {
            GF_EXP[i] = x;
            GF_LOG[x] = i;
            x <<= 1;
            if (x & 0x100) x ^= 0x11d;
        }
        for (let i = 255; i < 512; i++) GF_EXP[i] = GF_EXP[i - 255];
    }

    function gfMul(a, b) {
        if (a === 0 || b === 0) return 0;
        return GF_EXP[GF_LOG[a] + GF_LOG[b]];
    }

    function polyMul(p, q) {
        const res = new Uint8Array(p.length + q.length - 1);
        for (let i = 0; i < p.length; i++) {
            for (let j = 0; j < q.length; j++) {
                res[i + j] ^= gfMul(p[i], q[j]);
            }
        }
        return res;
    }

    function rsGenerator(eccCount) {
        let g = new Uint8Array([1]);
        for (let i = 0; i < eccCount; i++) {
            g = polyMul(g, new Uint8Array([1, GF_EXP[i]]));
        }
        return g;
    }

    function rsEncode(data, eccCount) {
        const gen = rsGenerator(eccCount);
        const msg = new Uint8Array(data.length + eccCount);
        msg.set(data);
        for (let i = 0; i < data.length; i++) {
            const coef = msg[i];
            if (coef !== 0) {
                for (let j = 0; j < gen.length; j++) {
                    msg[i + j] ^= gfMul(gen[j], coef);
                }
            }
        }
        return msg.slice(data.length);
    }

    // [version, totalDataBytes, eccPerBlock, numBlocks] for ECC Level L
    const VERSIONS = [
        [1, 19, 7, 1],
        [2, 34, 10, 1],
        [3, 55, 15, 1],
        [4, 80, 20, 1],
        [5, 108, 26, 1],
        [6, 136, 18, 2]
    ];

    const ALIGN_POS = {
        1: [],
        2: [6, 18],
        3: [6, 22],
        4: [6, 26],
        5: [6, 30],
        6: [6, 34]
    };

    function encodeByteQR(text) {
        const bytes = new TextEncoder().encode(text);
        let verInfo = null;
        for (const v of VERSIONS) {
            if (bytes.length + 2 <= v[1]) { // 4-bit mode + 8-bit count + terminator ~ 2 bytes overhead
                verInfo = v;
                break;
            }
        }
        if (!verInfo) verInfo = VERSIONS[VERSIONS.length - 1];

        const [ver, totalData, eccPerBlock, numBlocks] = verInfo;
        const size = 17 + ver * 4;

        // Build bitstream: mode 0100 (4 bits), count (8 bits), data bytes, terminator 0000
        const bits = [];
        const pushBits = (val, len) => {
            for (let i = len - 1; i >= 0; i--) bits.push((val >> i) & 1);
        };

        pushBits(0b0100, 4);
        const maxLen = Math.min(bytes.length, totalData - 2);
        pushBits(maxLen, 8);
        for (let i = 0; i < maxLen; i++) pushBits(bytes[i], 8);
        for (let i = 0; i < 4 && bits.length < totalData * 8; i++) bits.push(0);
        while (bits.length % 8 !== 0) bits.push(0);

        const dataBytes = [];
        for (let i = 0; i < bits.length; i += 8) {
            let b = 0;
            for (let j = 0; j < 8; j++) b = (b << 1) | bits[i + j];
            dataBytes.push(b);
        }
        const pads = [0xec, 0x11];
        let pIdx = 0;
        while (dataBytes.length < totalData) {
            dataBytes.push(pads[pIdx++ % 2]);
        }

        // Split blocks + interleave
        const blockLen = Math.floor(totalData / numBlocks);
        const blocks = [];
        const eccs = [];
        for (let b = 0; b < numBlocks; b++) {
            const chunk = Uint8Array.from(dataBytes.slice(b * blockLen, (b + 1) * blockLen));
            blocks.push(chunk);
            eccs.push(rsEncode(chunk, eccPerBlock));
        }

        const finalBytes = [];
        for (let i = 0; i < blockLen; i++) {
            for (let b = 0; b < numBlocks; b++) finalBytes.push(blocks[b][i]);
        }
        for (let i = 0; i < eccPerBlock; i++) {
            for (let b = 0; b < numBlocks; b++) finalBytes.push(eccs[b][i]);
        }

        // Build matrix
        const mat = Array.from({ length: size }, () => new Int8Array(size).fill(-1));
        const func = Array.from({ length: size }, () => new Uint8Array(size));

        const setFunc = (r, c, val) => {
            if (r >= 0 && r < size && c >= 0 && c < size) {
                mat[r][c] = val ? 1 : 0;
                func[r][c] = 1;
            }
        };

        const drawFinder = (r0, c0) => {
            for (let dr = -1; dr <= 7; dr++) {
                for (let dc = -1; dc <= 7; dc++) {
                    const r = r0 + dr, c = c0 + dc;
                    if (r < 0 || r >= size || c < 0 || c >= size) continue;
                    const inOuter = dr >= 0 && dr <= 6 && dc >= 0 && dc <= 6;
                    const onBorder = dr === 0 || dr === 6 || dc === 0 || dc === 6;
                    const inCenter = dr >= 2 && dr <= 4 && dc >= 2 && dc <= 4;
                    setFunc(r, c, inOuter && (onBorder || inCenter) ? 1 : 0);
                }
            }
        };

        drawFinder(0, 0);
        drawFinder(0, size - 7);
        drawFinder(size - 7, 0);

        // Alignment pattern (bottom-right only for v=2..6)
        const ap = ALIGN_POS[ver];
        if (ap.length === 2) {
            const r0 = ap[1], c0 = ap[1];
            for (let dr = -2; dr <= 2; dr++) {
                for (let dc = -2; dc <= 2; dc++) {
                    const dark = Math.max(Math.abs(dr), Math.abs(dc)) !== 1;
                    setFunc(r0 + dr, c0 + dc, dark ? 1 : 0);
                }
            }
        }

        // Timing patterns
        for (let i = 8; i < size - 8; i++) {
            if (!func[6][i]) setFunc(6, i, i % 2 === 0 ? 1 : 0);
            if (!func[i][6]) setFunc(i, 6, i % 2 === 0 ? 1 : 0);
        }

        // Dark module
        setFunc(4 * ver + 9, 8, 1);

        // Reserve format areas
        for (let i = 0; i < 9; i++) {
            if (!func[8][i]) func[8][i] = 1;
            if (!func[i][8]) func[i][8] = 1;
        }
        for (let i = 0; i < 8; i++) {
            if (!func[8][size - 1 - i]) func[8][size - 1 - i] = 1;
            if (!func[size - 1 - i][8]) func[size - 1 - i][8] = 1;
        }

        // Place data bits (zigzag)
        let bitIdx = 0;
        const totalBits = finalBytes.length * 8;
        let up = true;
        for (let right = size - 1; right >= 1; right -= 2) {
            if (right === 6) right = 5;
            for (let step = 0; step < size; step++) {
                const r = up ? size - 1 - step : step;
                for (let k = 0; k < 2; k++) {
                    const c = right - k;
                    if (!func[r][c]) {
                        let bit = 0;
                        if (bitIdx < totalBits) {
                            bit = (finalBytes[bitIdx >> 3] >> (7 - (bitIdx & 7))) & 1;
                        }
                        bitIdx++;
                        // Mask 0: (r + c) % 2 === 0
                        mat[r][c] = bit ^ (((r + c) % 2 === 0) ? 1 : 0);
                    }
                }
            }
            up = !up;
        }

        // Format info for ECC L (01) and Mask 0 (000) -> 01000
        // Precomputed BCH(15,5) + mask 0x5412 for L+mask0 = 0x77c4
        const fmt = 0x77c4;
        for (let i = 0; i <= 5; i++) mat[8][i] = (fmt >> (14 - i)) & 1;
        mat[8][7] = (fmt >> 8) & 1;
        mat[8][8] = (fmt >> 7) & 1;
        mat[7][8] = (fmt >> 6) & 1;
        for (let i = 9; i <= 14; i++) mat[14 - i][8] = (fmt >> (14 - i)) & 1;

        for (let i = 0; i <= 6; i++) mat[size - 1 - i][8] = (fmt >> (14 - i)) & 1;
        for (let i = 7; i <= 14; i++) mat[8][size - 15 + i] = (fmt >> (14 - i)) & 1;

        return { size, mat };
    }

    function renderQrSvg(text, pxSize = 180) {
        const { size, mat } = encodeByteQR(text);
        const quiet = 2;
        const total = size + quiet * 2;
        let paths = '';
        for (let r = 0; r < size; r++) {
            for (let c = 0; c < size; c++) {
                if (mat[r][c] === 1) {
                    paths += `<rect x="${c + quiet}" y="${r + quiet}" width="1" height="1"/>`;
                }
            }
        }
        return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${total} ${total}" width="${pxSize}" height="${pxSize}" shape-rendering="crispEdges"><rect width="${total}" height="${total}" fill="#ffffff"/><g fill="#0f172a">${paths}</g></svg>`;
    }

    global.KolayQR = { renderSvg: renderQrSvg, encode: encodeByteQR };
})(window);
