// "Download PDF": turns each certificate on the page into one A4 landscape PDF page, in the browser.
// No print window, so the printer choice (e.g. "Microsoft Print to PDF" set to portrait) can't rotate or cut it.
// Uses html-to-image (renders the page exactly as the browser shows it, Arabic included) and jsPDF.
(function () {
    'use strict';

    var MAX_PAGES = 200;

    function sheets() { return Array.prototype.slice.call(document.querySelectorAll('.sheet')); }

    function toDataUrl(blob) {
        return new Promise(function (resolve, reject) {
            var r = new FileReader();
            r.onload = function () { resolve(r.result); };
            r.onerror = reject;
            r.readAsDataURL(blob);
        });
    }

    // Fallback when html-to-image can't read the Google Fonts stylesheet: fetch it and inline every font file,
    // so the PDF uses the same fonts as the screen (blackletter title, Cairo for Arabic, Poppins).
    var fontCssCache = null;
    async function fetchFontCss() {
        if (fontCssCache !== null) return fontCssCache;
        var css = '';
        var links = document.querySelectorAll('link[rel=stylesheet][href*="fonts.googleapis.com"]');
        for (var i = 0; i < links.length; i++) {
            var text = await (await fetch(links[i].href)).text();
            var urls = text.match(/url\((['"]?)[^)'"]+\1\)/g) || [];
            for (var j = 0; j < urls.length; j++) {
                var url = urls[j].replace(/^url\((['"]?)/, '').replace(/['"]?\)$/, '');
                var data = await toDataUrl(await (await fetch(url)).blob());
                text = text.split(url).join(data);
            }
            css += text;
        }
        fontCssCache = css;
        return css;
    }

    /** Builds the PDF. onProgress(done, total) is called before each page. Returns a jsPDF document. */
    async function build(onProgress) {
        var list = sheets();
        if (list.length === 0) throw new Error('No certificate on this page.');
        if (list.length > MAX_PAGES) {
            throw new Error('More than ' + MAX_PAGES + ' certificates: use Print instead (choose "Save as PDF"), or import smaller Excel files.');
        }
        // Sharper pages for a few certificates, smaller files for big batches (QR codes stay scannable).
        var ratio = list.length <= 20 ? 3 : list.length <= 80 ? 2.2 : 1.6;

        if (document.fonts) await document.fonts.ready;
        list.forEach(function (s) { s.style.zoom = ''; }); // real A4 size while capturing
        try {
            var fontEmbedCSS = '';
            try { fontEmbedCSS = await htmlToImage.getFontEmbedCSS(list[0]); } catch (e) { fontEmbedCSS = ''; }
            if (!fontEmbedCSS) fontEmbedCSS = await fetchFontCss();
            var pdf = new window.jspdf.jsPDF({ orientation: 'landscape', unit: 'mm', format: 'a4', compress: true });
            for (var i = 0; i < list.length; i++) {
                if (onProgress) onProgress(i + 1, list.length);
                var s = list[i];
                var img = await htmlToImage.toJpeg(s, {
                    quality: 0.93,
                    pixelRatio: ratio,
                    backgroundColor: '#ffffff',
                    fontEmbedCSS: fontEmbedCSS,
                    width: s.offsetWidth,
                    height: s.offsetHeight,
                    style: { margin: '0', boxShadow: 'none', zoom: '1' }
                });
                if (i > 0) pdf.addPage('a4', 'landscape');
                pdf.addImage(img, 'JPEG', 0, 0, 297, 210, undefined, 'FAST');
            }
            return pdf;
        } finally {
            window.dispatchEvent(new Event('resize')); // shrink back to fit the window
        }
    }

    window.CertificatePdf = { build: build };

    document.addEventListener('click', async function (e) {
        var btn = e.target.closest('[data-download-pdf]');
        if (!btn || btn.disabled) return;
        var label = btn.innerHTML;
        btn.disabled = true;
        try {
            var pdf = await build(function (done, total) {
                btn.textContent = total > 1 ? 'Making PDF… ' + done + ' / ' + total : 'Making PDF…';
            });
            pdf.save(btn.getAttribute('data-filename') || 'certificate.pdf');
        } catch (err) {
            alert('The PDF could not be made: ' + (err && err.message ? err.message : err));
        } finally {
            btn.innerHTML = label;
            btn.disabled = false;
        }
    });
})();
