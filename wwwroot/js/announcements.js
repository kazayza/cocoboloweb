// «ما الجديد والمناسبات» — مؤثرات خفيفة: ألعاب نارية، كونفيتي، نجوم، زينة، عدّ تنازلي، وشارة القائمة.
window.cocoboloAnnouncements = (function () {
    const reduced = () => matchMedia('(prefers-reduced-motion: reduce)').matches;
    let cv = null, ctx = null, W = 0, H = 0, parts = [], rockets = [], mode = null, raf = null, lastLaunch = 0;
    const GOLD = ['#f6e27a', '#e8c855', '#d4af37', '#fff3c4', '#c79a2e'];
    const CONF = ['#d4af37', '#e8c855', '#7fb3a3', '#3f6ea8', '#fdf6e0', '#c96f4a'];

    function ensureCanvas() {
        if (cv) return true;
        cv = document.getElementById('ann-fx');
        if (!cv) return false;
        ctx = cv.getContext('2d');
        const resize = () => { W = cv.width = innerWidth; H = cv.height = innerHeight; };
        addEventListener('resize', resize); resize();
        return true;
    }
    function explode(x, y) {
        const n = 70 + Math.random() * 40;
        for (let i = 0; i < n; i++) {
            const a = Math.random() * Math.PI * 2, sp = 1.2 + Math.random() * 4.6;
            parts.push({ x, y, vx: Math.cos(a) * sp, vy: Math.sin(a) * sp - 0.6, life: 1,
                decay: .008 + Math.random() * .01, c: GOLD[(Math.random() * GOLD.length) | 0],
                r: 1.4 + Math.random() * 1.8 });
        }
    }
    function confettiBurst() {
        for (let i = 0; i < 130; i++) {
            parts.push({ conf: true, x: Math.random() * W, y: -20 - Math.random() * H * .35,
                vx: (Math.random() - .5) * 1.4, vy: 1.6 + Math.random() * 2.4, life: 1, decay: .0016,
                c: CONF[(Math.random() * CONF.length) | 0], w: 6 + Math.random() * 6, h: 4 + Math.random() * 5,
                rot: Math.random() * Math.PI, vr: (Math.random() - .5) * .22, sway: Math.random() * Math.PI * 2 });
        }
    }
    function loop(t) {
        ctx.clearRect(0, 0, W, H);
        if (mode === 'fireworks' && t - lastLaunch > 850) {
            lastLaunch = t;
            rockets.push({ x: W * (.12 + Math.random() * .76), y: H + 6, vy: -(9 + Math.random() * 3.5), ty: H * (.14 + Math.random() * .3) });
        }
        rockets = rockets.filter(r => {
            r.y += r.vy;
            ctx.globalAlpha = .9; ctx.fillStyle = '#ffe9a8';
            ctx.beginPath(); ctx.arc(r.x, r.y, 2.2, 0, 7); ctx.fill();
            if (r.y <= r.ty) { explode(r.x, r.y); return false; }
            return true;
        });
        parts = parts.filter(p => {
            p.life -= p.decay;
            if (p.life <= 0 || p.y > H + 30) return false;
            if (p.conf) {
                p.sway += .05; p.x += p.vx + Math.sin(p.sway) * 1.1; p.y += p.vy; p.rot += p.vr;
                ctx.save(); ctx.translate(p.x, p.y); ctx.rotate(p.rot);
                ctx.globalAlpha = Math.min(1, p.life * 1.6); ctx.fillStyle = p.c;
                ctx.fillRect(-p.w / 2, -p.h / 2, p.w, p.h); ctx.restore();
            } else {
                p.vy += .045; p.vx *= .985; p.vy *= .99; p.x += p.vx; p.y += p.vy;
                ctx.globalAlpha = Math.max(0, p.life); ctx.fillStyle = p.c;
                ctx.beginPath(); ctx.arc(p.x, p.y, p.r, 0, 7); ctx.fill();
            }
            return true;
        });
        ctx.globalAlpha = 1;
        if (mode || parts.length || rockets.length) raf = requestAnimationFrame(loop);
        else { raf = null; ctx.clearRect(0, 0, W, H); }
    }
    function setFx(m) {
        if (!ensureCanvas()) return;
        mode = reduced() ? null : m; parts = []; rockets = [];
        if (mode === 'confetti') { confettiBurst(); setTimeout(confettiBurst, 900); }
        if (mode && !raf) raf = requestAnimationFrame(loop);
        if (!mode && ctx) ctx.clearRect(0, 0, W, H);
    }

    return {
        // تشغيل مشهد: newyear / ramadan / eid / birthday / whatsnew / custom
        play: function (scene) {
            document.querySelectorAll('.ann-sky[data-stars]').forEach(sky => {
                if (sky.dataset.filled) return;
                sky.dataset.filled = '1';
                const n = +sky.dataset.stars;
                for (let i = 0; i < n; i++) {
                    const s = document.createElement('span'); s.className = 'ann-star';
                    s.style.top = (Math.random() * 88) + '%'; s.style.right = (Math.random() * 96) + '%';
                    const sz = 2 + Math.random() * 2.4; s.style.width = s.style.height = sz + 'px';
                    s.style.animationDelay = (Math.random() * 2.6) + 's';
                    sky.appendChild(s);
                }
            });
            const bunt = document.querySelector('.ann-bunting');
            if (bunt && !bunt.dataset.filled) {
                bunt.dataset.filled = '1';
                const colors = ['#d4af37', '#274a7d', '#4d8574', '#e8c855', '#7a4a6e'];
                for (let k = 0; k < 15; k++) {
                    const f = document.createElement('i');
                    f.style.background = colors[k % colors.length];
                    bunt.appendChild(f);
                }
            }
            if (scene === 'newyear') {
                setFx('fireworks');
                const count = document.querySelector('.ann-count');
                const year = document.querySelector('.ann-year');
                if (count && year) {
                    year.classList.remove('go'); year.hidden = true; count.style.display = 'flex';
                    const nums = count.querySelectorAll('.ann-n');
                    nums.forEach(n => n.classList.remove('go'));
                    if (reduced()) {
                        count.style.display = 'none'; year.hidden = false; year.classList.add('go');
                    } else {
                        nums.forEach((n, i) => setTimeout(() => n.classList.add('go'), 250 + i * 520));
                        setTimeout(() => {
                            count.style.display = 'none'; year.hidden = false; year.classList.add('go');
                            if (ensureCanvas()) explode(W * .5, H * .3);
                        }, 250 + 3 * 520);
                    }
                }
            } else if (scene === 'birthday') {
                setFx('confetti');
            } else {
                setFx(null);
            }
        },
        stop: function () { setFx(null); },
        // شارة «جديد» بجانب روابط القائمة الظاهرة فقط — من لا يرى الرابط لا يرى الشارة.
        applyBadges: function (urls) {
            const wanted = new Set((urls || []).map(u => u.toLowerCase()));
            document.querySelectorAll('.ann-nav-badge').forEach(b => b.remove());
            if (!wanted.size) return;
            document.querySelectorAll('.erp-sidebar a[href]').forEach(a => {
                let path;
                try { path = new URL(a.href, location.origin).pathname; } catch { return; }
                if (path.length > 1) path = path.replace(/\/+$/, '');
                if (!wanted.has(path.toLowerCase())) return;
                const badge = document.createElement('span');
                badge.className = 'ann-nav-badge';
                badge.textContent = 'جديد';
                a.appendChild(badge);
            });
        }
    };
})();
