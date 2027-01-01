// ═══════════════ Download File Functions ═══════════════

window.downloadFileFromBase64 = function (base64, fileName) {
    const link = document.createElement('a');
    link.href = 'data:application/vnd.openxmlformats-officedocument.spreadsheetml.sheet;base64,' + base64;
    link.download = fileName;
    document.body.appendChild(link);
    link.click();
    document.body.removeChild(link);
};

window.downloadFile = function (fileName, contentType, base64) {
    const link = document.createElement('a');
    link.href = `data:${contentType};base64,${base64}`;
    link.download = fileName;
    document.body.appendChild(link);
    link.click();
    document.body.removeChild(link);
};
window.printPage = function () { window.print(); };

// ═══════════════════════════════════════════
// ⭐ Notification Sound - تشغيل صوت الإشعارات
// ═══════════════════════════════════════════

// الحل: نعمل pre-load للأوديو بعد أول تفاعل من المستخدم
(function () {
    let _audio = null;
    let _unlocked = false;

    // نجهز الأوديو مرة واحدة ونحتفظ بيه
    function initAudio() {
        if (_audio) return;
        _audio = new Audio('/sounds/notification.mp3');
        _audio.preload = 'auto';
        _audio.volume = 0.7;
    }

    // callback يناديه Blazor لما يعوز يعرف الـ Audio اتفتح
    let _onUnlockedCallback = null;

    window.setOnAudioUnlocked = function (dotNetRef) {
        _onUnlockedCallback = dotNetRef;
        // لو الـ audio اتفتح بالفعل قبل ما Blazor يسجل → نناديه فوراً
        if (_unlocked && _onUnlockedCallback) {
            _onUnlockedCallback.invokeMethodAsync('OnAudioUnlocked').catch(() => {});
        }
    };

    // بعد أول تفاعل (click/keydown/touchstart) → نعمل unlock
    function unlockAudio() {
        if (_unlocked) return;
        initAudio();
        // نشغل الصوت بصوت = 0 عشان نفتح قناة الأوديو
        _audio.volume = 0;
        _audio.play()
            .then(() => {
                _audio.pause();
                _audio.currentTime = 0;
                _audio.volume = 0.7;
                _unlocked = true;
                console.log('✅ Audio unlocked successfully');
                // نبلغ Blazor إن الـ Audio اتفتح
                if (_onUnlockedCallback) {
                    _onUnlockedCallback.invokeMethodAsync('OnAudioUnlocked').catch(() => {});
                }
            })
            .catch(() => {
                // ممكن يفشل أول مرة - مش مشكلة
            });
    }

    // نستمع لأي تفاعل من المستخدم
    ['click', 'keydown', 'touchstart', 'mousedown'].forEach(event => {
        document.addEventListener(event, unlockAudio, { once: false, passive: true });
    });

    // الدالة اللي بيناديها Blazor
    window.playNotificationSound = function () {
        try {
            initAudio();

            if (_unlocked) {
                // الطريق العادي — الأوديو مفتوح
                _audio.currentTime = 0;
                _audio.volume = 0.7;
                _audio.play().catch(err => {
                    console.warn('⚠️ Sound play failed:', err);
                });
            } else {
                // fallback — نحاول نشغله على أمل
                const fallback = new Audio('/sounds/notification.mp3');
                fallback.volume = 0.7;
                fallback.play().catch(() => {
                    console.warn('⚠️ Audio still locked - user must interact with page first');
                });
            }
        } catch (error) {
            console.error('❌ Error playing notification sound:', error);
        }
    };
})();

// هل تبويبة المتصفح مخفية؟ (جرس الإشعارات يوقف سؤاله الدوري وهي مخفية)
window.cocoboloPageHidden = function () {
    return document.hidden;
};


// ═══════════════════════════════════════════
// ⭐ Idle Logout - تسجيل خروج تلقائي
// ═══════════════════════════════════════════
window.idleLogout = {
    timer: null,
    minutes: 30,  // ⏰ مدة الـ Idle (غيرها لو حابب)
    dotNetRef: null,

    start: function (dotNetReference) {
        this.dotNetRef = dotNetReference;
        const self = this;

        const resetTimer = () => {
            clearTimeout(self.timer);
            self.timer = setTimeout(() => {
                if (self.dotNetRef) {
                    self.dotNetRef.invokeMethodAsync('OnIdleTimeout');
                }
            }, self.minutes * 60 * 1000);
        };

        // الأحداث اللي تعتبر نشاط
        ['mousemove', 'keydown', 'mousedown', 'touchstart', 'scroll', 'click']
            .forEach(event => {
                document.addEventListener(event, resetTimer, { passive: true });
            });

        // ابدأ المؤقت
        resetTimer();
        console.log('✅ Idle Logout activated - ' + this.minutes + ' minutes');
    },

    stop: function () {
        clearTimeout(this.timer);
        this.dotNetRef = null;
    }
};

// ═══════════════ Zaki FAB — سحب وحفظ المكان (P4) ═══════════════

window.zakiFabDragged = false;

window.zakiInitFab = function () {
    const btn = document.getElementById('zakiFab');
    if (!btn || btn.dataset.zakiInit === '1') return;
    btn.dataset.zakiInit = '1';

    const MARGIN = 24;

    // يبقي الزر كاملًا داخل الشاشة بهامش آمن. موضع محفوظ مقصوص عند
    // حافة (من مقاس شاشة مختلف أو قياس قبل اكتمال التنسيق) يُلغى
    // ويرجع الزر لركنه الافتراضي بدل بقائه نصف مقصوص فوق المحتوى.
    function clampFab(resetIfClipped) {
        const rect = btn.getBoundingClientRect();
        if (!rect.width || !rect.height) return;
        const clipped = rect.left < 2 || rect.top < 2 ||
            rect.right > window.innerWidth - 2 || rect.bottom > window.innerHeight - 2;
        if (clipped && resetIfClipped) {
            // الركن الافتراضي في العرض العادي أسفل اليسار، بعيدًا عن
            // القائمة الجانبية اليمنى حتى لا يغطي آخر عناصرها.
            btn.style.left = 'auto';
            btn.style.right = (window.innerWidth <= 768
                ? 12
                : Math.max(MARGIN, window.innerWidth - rect.width - 24)) + 'px';
            btn.style.bottom = (window.innerWidth <= 768 ? 12 : 24) + 'px';
            try { localStorage.removeItem('zakiFabPos'); } catch (e) { }
            return;
        }
        const right = window.innerWidth - rect.right;
        const bottom = window.innerHeight - rect.bottom;
        const maxRight = Math.max(MARGIN, window.innerWidth - rect.width - MARGIN);
        const maxBottom = Math.max(MARGIN, window.innerHeight - rect.height - MARGIN);
        btn.style.left = 'auto';
        btn.style.right = Math.max(MARGIN, Math.min(right, maxRight)) + 'px';
        btn.style.bottom = Math.max(MARGIN, Math.min(bottom, maxBottom)) + 'px';
    }

    // حمّل المكان المحفوظ — إلا في العرض الضيق، حيث يبقى الزر
    // الصغير في الركن حتى لا يغطي بطاقة أو رقمًا بموضع قديم.
    try {
        const saved = window.innerWidth > 768 ? localStorage.getItem('zakiFabPos') : null;
        if (saved) {
            const p = saved.split('|');
            const right = parseFloat(p[0]);
            const bottom = parseFloat(p[1]);
            if (!isNaN(right) && !isNaN(bottom)) {
                btn.style.left = 'auto';
                btn.style.right = Math.max(MARGIN, Math.min(right, window.innerWidth - btn.offsetWidth - MARGIN)) + 'px';
                btn.style.bottom = Math.max(MARGIN, Math.min(bottom, window.innerHeight - btn.offsetHeight - MARGIN)) + 'px';
            }
        }
    } catch (e) { }

    // القياس الأول قد يسبق اكتمال التنسيق/الخط؛ أعد الضبط بعد الرسم
    // وبعد استقرار التخطيط حتى لا يبقى الزر مقصوصًا عند حافة.
    requestAnimationFrame(function () { clampFab(true); });
    setTimeout(function () { clampFab(true); }, 600);

    let dragging = false, moved = false;
    let startX = 0, startY = 0, startRight = 0, startBottom = 0;

    btn.addEventListener('pointerdown', function (e) {
        dragging = true;
        moved = false;
        startX = e.clientX;
        startY = e.clientY;
        const rect = btn.getBoundingClientRect();
        startRight = window.innerWidth - rect.right;
        startBottom = window.innerHeight - rect.bottom;
        try { btn.setPointerCapture(e.pointerId); } catch (ex) { }
        e.preventDefault();
    });

    btn.addEventListener('pointermove', function (e) {
        if (!dragging) return;
        const dx = e.clientX - startX;
        const dy = e.clientY - startY;
        if (!moved && Math.abs(dx) + Math.abs(dy) < 8) return;
        moved = true;
        btn.classList.add('zk-dragging');

        const maxRight = window.innerWidth - btn.offsetWidth - MARGIN;
        const maxBottom = window.innerHeight - btn.offsetHeight - MARGIN;
        btn.style.left = 'auto';
        btn.style.right = Math.max(MARGIN, Math.min(startRight - dx, maxRight)) + 'px';
        btn.style.bottom = Math.max(MARGIN, Math.min(startBottom - dy, maxBottom)) + 'px';
    });

    function endDrag() {
        if (!dragging) return;
        dragging = false;
        btn.classList.remove('zk-dragging');
        if (moved) {
            window.zakiFabDragged = true;
            setTimeout(function () { window.zakiFabDragged = false; }, 300);
            try {
                const rect = btn.getBoundingClientRect();
                localStorage.setItem('zakiFabPos',
                    (window.innerWidth - rect.right) + '|' + (window.innerHeight - rect.bottom));
            } catch (e) { }
        }
    }

    // الصور جوّه الزرار ممنوع المتصفح يسحبها سحب أصلي
    btn.addEventListener('dragstart', function (e) { e.preventDefault(); });

    btn.addEventListener('pointerup', endDrag);
    btn.addEventListener('pointercancel', endDrag);

    // لما المقاس يتغير نرجع الزرار جوه الشاشة
    window.addEventListener('resize', function () {
        if (window.innerWidth <= 768) {
            btn.style.left = 'auto';
            btn.style.right = '12px';
            btn.style.bottom = '12px';
            window.zakiAnchorPanel();
            return;
        }
        clampFab(false);
        window.zakiAnchorPanel();
    });
};

window.zakiFabWasDragged = function () {
    return window.zakiFabDragged === true;
};

// يثبت النافذة الصغيرة جنب الزرار (بتتنادى بعد كل رسم)
window.zakiAnchorPanel = function () {
    const btn = document.getElementById('zakiFab');
    const panel = document.getElementById('zakiMiniPanel');
    if (!btn || !panel) return;

    const MARGIN = 12;
    const rect = btn.getBoundingClientRect();
    const right = window.innerWidth - rect.right;
    const bottom = window.innerHeight - rect.bottom;

    const maxPanelRight = Math.max(MARGIN, window.innerWidth - panel.offsetWidth - MARGIN);
    panel.style.left = 'auto';
    panel.style.right = Math.max(MARGIN, Math.min(right, maxPanelRight)) + 'px';
    const panelBottom = bottom + rect.height + 12;
    panel.style.bottom = panelBottom + 'px';
    // لا تصعد اللوحة فوق الترويسة أبدًا (أزرار الثيم/الخط تبقى مكشوفة):
    // سقف ارتفاعها ما بين موضعها وأسفل الترويسة بهامش آمن
    const maxPanelHeight = Math.max(320, window.innerHeight - 76 - panelBottom);
    panel.style.maxHeight = maxPanelHeight + 'px';
    // الارتفاع يُضبط صراحة كل مرة: قيمة قديمة صغيرة من مقاس شاشة سابق
    // كانت تبقى وتخنق المحادثة حتى بعد تكبير الشاشة
    panel.style.height = Math.min(720, maxPanelHeight) + 'px';
};


// احتياطي: لو Blazor مناداش zakiInitFab (كاش قديم مثلًا) — نشغله لوحده أول ما الزرار يظهر
(function zakiFabAutoInit() {
    let tries = 0;
    const timer = setInterval(function () {
        tries++;
        if (document.getElementById('zakiFab')) {
            clearInterval(timer);
            if (window.zakiInitFab) window.zakiInitFab();
        } else if (tries > 40) {
            clearInterval(timer);
        }
    }, 500);
})();

// تحميل سكربتات صفحة واحدة عند الحاجة فقط، مع انتظار اكتمالها قبل
// استدعاء دوالها من Blazor. ملحوظة حاسمة: استدعاء
// JS.InvokeVoidAsync("cocoboloLoadScripts", new[] { "a", "b" })
// يفكك المصفوفة إلى وسيطين منفصلين بسبب params object?[]، لذلك
// يقبل المحمّل مصفوفة أو نصًا أو وسائط متعددة حتى لا ينكسر بصمت.
window.cocoboloLoadScripts = function () {
    const urls = [];
    const collect = function (value) {
        if (Array.isArray(value)) value.forEach(collect);
        else if (typeof value === 'string' && value) urls.push(value);
    };
    Array.prototype.forEach.call(arguments, collect);

    window.__cocoboloScriptPromises = window.__cocoboloScriptPromises || {};
    const loadOne = function (url) {
        if (window.__cocoboloScriptPromises[url]) return window.__cocoboloScriptPromises[url];
        window.__cocoboloScriptPromises[url] = new Promise(function (resolve, reject) {
            const existing = document.querySelector('script[data-cocobolo-src="' + url + '"]');
            if (existing && existing.dataset.loaded === '1') { resolve(); return; }
            const script = existing || document.createElement('script');
            script.dataset.cocoboloSrc = url;
            script.onload = function () { script.dataset.loaded = '1'; resolve(); };
            script.onerror = function () {
                delete window.__cocoboloScriptPromises[url];
                console.error('[COCOBOLO charts] تعذر تحميل ملف الرسم:', url);
                reject(new Error('تعذر تحميل ملف الرسم: ' + url));
            };
            if (!existing) {
                script.src = url;
                document.head.appendChild(script);
            }
        });
        return window.__cocoboloScriptPromises[url];
    };
    return urls.reduce(function (chain, url) {
        return chain.then(function () { return loadOne(url); });
    }, Promise.resolve());
};

// ApexCharts تأتي من حزمة Blazor-ApexCharts المحلية نفسها (نفس نسخة
// مكوّنات <ApexChart>) حتى لا تتنافس نسختان عالميتان. لا ننتظر مكوّنًا
// قد لا يوجد في الصفحة أصلًا (تحليلات المبيعات)، ولا نحمّل CDN قديمًا
// إلا إذا فشل الملف المحلي.
window.cocoboloEnsureApex = function () {
    if (window.ApexCharts) return Promise.resolve(true);
    if (window.__cocoboloApexPromise) return window.__cocoboloApexPromise;

    window.__cocoboloApexPromise = (async function () {
        try {
            const module = await import('/_content/Blazor-ApexCharts/js/apexcharts.esm.js?ver=6.5.0');
            window.ApexCharts = module.default || module.ApexCharts || window.ApexCharts;
        } catch (localError) {
            console.error('[COCOBOLO charts] تعذر تحميل ApexCharts المحلي، نجرب الاحتياطي.', localError);
            await window.cocoboloLoadScripts('https://cdn.jsdelivr.net/npm/apexcharts@3.45.1/dist/apexcharts.min.js');
        }
        if (!window.ApexCharts) throw new Error('ApexCharts غير متاح بعد التحميل');
        return true;
    })();

    window.__cocoboloApexPromise.catch(function () {
        window.__cocoboloApexPromise = null;
    });
    return window.__cocoboloApexPromise;
};

// ─── اختيار خط شخصي ───
// الافتراضي خط النظام؛ اختيار المستخدم يُحفظ في متصفحه ويُطبق فورًا
// على المشروع كله. يُحمَّل ملف الخط المختار وحده، وعند فتح قائمة
// الاختيار أول مرة تُحمَّل بقية الخطوط لمعاينة كل خط بخطه نفسه.
window.cocoboloFont = (function () {
    var KEY = 'cocobolo.font';
    var FAMILIES = {
        tajawal: 'Tajawal:wght@400;500;700;800',
        cairo: 'Cairo:wght@400;600;700;800',
        almarai: 'Almarai:wght@400;700;800',
        plex: 'IBM+Plex+Sans+Arabic:wght@400;500;600;700',
        rubik: 'Rubik:wght@400;500;600;700'
    };
    function load(key) {
        if (!FAMILIES[key] || document.getElementById('cocobolo-font-' + key)) return;
        var link = document.createElement('link');
        link.id = 'cocobolo-font-' + key;
        link.rel = 'stylesheet';
        link.href = 'https://fonts.googleapis.com/css2?family=' + FAMILIES[key] + '&display=swap';
        document.head.appendChild(link);
    }
    function apply(key) {
        if (key && FAMILIES[key]) {
            load(key);
            document.documentElement.dataset.font = key;
        } else {
            delete document.documentElement.dataset.font;
        }
    }
    return {
        get: function () {
            // المطبق فعليًا على الصفحة هو المرجع أولًا، ثم المحفوظ.
            if (document.documentElement.dataset.font) return document.documentElement.dataset.font;
            try { return localStorage.getItem(KEY) || 'system'; } catch (e) { return 'system'; }
        },
        set: function (key) {
            try {
                if (key === 'system') localStorage.removeItem(KEY);
                else localStorage.setItem(KEY, key);
            } catch (e) { }
            apply(key === 'system' ? null : key);
        },
        loadAll: function () { Object.keys(FAMILIES).forEach(load); }
    };
})();
