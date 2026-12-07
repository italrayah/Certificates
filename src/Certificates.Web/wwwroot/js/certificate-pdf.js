// "Download PDF": turns each certificate on the page into an A4 landscape PDF page, in the browser.
// No print window, so the printer choice (e.g. "Microsoft Print to PDF" set to portrait) can't rotate or cut it.
// Uses html-to-image (renders the page exactly as the browser shows it, Arabic included) and jsPDF.
// "Separate PDFs (ZIP)": one PDF file per certificate, all in one ZIP download (JSZip).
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
    // so the PDF uses the same fonts as the screen (Amiri and Cinzel titles, Cairo, Cormorant Garamond).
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

    /**
     * Captures every certificate on the page as a JPEG and hands each one to onPage(image, sheet, index, total).
     * Pages are shown at their real A4 size while capturing, then shrunk back to fit the window.
     */
    async function capture(onPage) {
        var list = sheets();
        if (list.length === 0) throw new Error('No certificate on this page.');
        if (list.length > MAX_PAGES) {
            throw new Error('More than ' + MAX_PAGES + ' certificates: use Print instead (choose "Save as PDF"), or import smaller Excel files.');
        }
        // Sharper pages for a few certificates, smaller files for big batches (QR codes stay scannable).
        var ratio = list.length <= 20 ? 3 : list.length <= 80 ? 2.2 : 1.6;

        if (document.fonts) await document.fonts.ready;
        list.forEach(function (s) { s.style.zoom = ''; });
        try {
            var fontEmbedCSS = '';
            try { fontEmbedCSS = await htmlToImage.getFontEmbedCSS(list[0]); } catch (e) { fontEmbedCSS = ''; }
            if (!fontEmbedCSS) fontEmbedCSS = await fetchFontCss();
            for (var i = 0; i < list.length; i++) {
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
                await onPage(img, s, i, list.length);
            }
        } finally {
            window.dispatchEvent(new Event('resize'));
        }
    }

    function newPdf() { return new window.jspdf.jsPDF({ orientation: 'landscape', unit: 'mm', format: 'a4', compress: true }); }

    /** One PDF with a page per certificate. onProgress(done, total). Returns a jsPDF document. */
    async function build(onProgress) {
        var pdf = newPdf();
        await capture(function (img, sheet, i, total) {
            if (onProgress) onProgress(i + 1, total);
            if (i > 0) pdf.addPage('a4', 'landscape');
            pdf.addImage(img, 'JPEG', 0, 0, 297, 210, undefined, 'FAST');
        });
        return pdf;
    }

    /** A ZIP with one PDF per certificate, named after the certificate. Returns a Blob. */
    async function buildZip(onProgress) {
        var zip = new JSZip();
        var used = {};
        await capture(function (img, sheet, i, total) {
            if (onProgress) onProgress(i + 1, total);
            var pdf = newPdf();
            pdf.addImage(img, 'JPEG', 0, 0, 297, 210, undefined, 'FAST');
            var name = sheet.getAttribute('data-filename') || ('certificate-' + (i + 1) + '.pdf');
            if (used[name]) name = name.replace(/\.pdf$/i, ' (' + (++used[name]) + ').pdf'); else used[name] = 1;
            zip.file(name, pdf.output('arraybuffer'));
        });
        return zip.generateAsync({ type: 'blob', compression: 'STORE' }); // PDFs are already compressed
    }

    function saveBlob(blob, name) {
        var a = document.createElement('a');
        a.href = URL.createObjectURL(blob);
        a.download = name;
        document.body.appendChild(a);
        a.click();
        setTimeout(function () { URL.revokeObjectURL(a.href); a.remove(); }, 2000);
    }

    window.CertificatePdf = { build: build, buildZip: buildZip };

    async function run(btn, work) {
        if (btn.disabled) return;
        var label = btn.innerHTML;
        btn.disabled = true;
        try { await work(); }
        catch (err) { alert('The PDF could not be made: ' + (err && err.message ? err.message : err)); }
        finally { btn.innerHTML = label; btn.disabled = false; }
    }

    document.addEventListener('click', function (e) {
        var pdfBtn = e.target.closest('[data-download-pdf]');
        if (pdfBtn) {
            run(pdfBtn, async function () {
                var pdf = await build(function (done, total) {
                    pdfBtn.textContent = total > 1 ? 'Making PDF… ' + done + ' / ' + total : 'Making PDF…';
                });
                pdf.save(pdfBtn.getAttribute('data-filename') || 'certificate.pdf');
            });
            return;
        }
        var zipBtn = e.target.closest('[data-download-zip]');
        if (zipBtn) {
            run(zipBtn, async function () {
                var blob = await buildZip(function (done, total) { zipBtn.textContent = 'Making PDFs… ' + done + ' / ' + total; });
                saveBlob(blob, zipBtn.getAttribute('data-filename') || 'certificates.zip');
            });
        }
    });

    // ?download=pdf or ?download=zip (links on the recipient's list page) starts the download once the page is ready.
    var auto = new URLSearchParams(location.search).get('download');
    if (auto === 'pdf' || auto === 'zip') {
        window.addEventListener('load', function () {
            var btn = document.querySelector(auto === 'zip' ? '[data-download-zip]' : '[data-download-pdf]');
            if (btn) setTimeout(function () { btn.click(); }, 300);
        });
    }
})();
