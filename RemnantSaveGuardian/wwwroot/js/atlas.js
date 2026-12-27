(() => {
    const dialog = document.getElementById('atlas-view');
    const stage = dialog.querySelector('.atlas-stage');
    const image = stage.querySelector('img');
    const output = dialog.querySelector('output');
    let x = 0, y = 0, scale = 1, fit = 1, fitted = true, pointer = null;
    const clamp = (v, min, max) => Math.min(max, Math.max(min, v));

    function paint() {
        const maxX = Math.max(0, (image.naturalWidth * scale - stage.clientWidth) / 2);
        const maxY = Math.max(0, (image.naturalHeight * scale - stage.clientHeight) / 2);
        x = clamp(x, -maxX, maxX);
        y = clamp(y, -maxY, maxY);
        image.style.transform = 'translate(-50%, -50%) translate(' + x + 'px,' + y + 'px) scale(' + scale + ')';
        output.value = Math.round(scale * 100) + '%';
        stage.classList.toggle('can-pan', maxX > 0 || maxY > 0);
    }

    function layout() {
        if (!dialog.open || !image.naturalWidth || !stage.clientHeight) return;
        fit = Math.min(stage.clientWidth / image.naturalWidth, stage.clientHeight / image.naturalHeight);
        if (fitted) { scale = fit; x = y = 0; }
        paint();
    }

    function zoom(next, event) {
        const box = stage.getBoundingClientRect();
        const px = event ? event.clientX - box.left - box.width / 2 : 0;
        const py = event ? event.clientY - box.top - box.height / 2 : 0;
        const old = scale;
        scale = clamp(next, Math.min(fit, 1), Math.max(6, fit * 2));
        fitted = Math.abs(scale - fit) < 0.0001;
        x = px + (x - px) * scale / old;
        y = py + (y - py) * scale / old;
        paint();
    }

    document.addEventListener('click', event => {
        const button = event.target.closest('[data-atlas-open]');
        if (!button) return;
        const preview = button.querySelector('img');
        image.alt = preview.alt;
        dialog.querySelector('strong').textContent = preview.alt;
        dialog.querySelector('.atlas-legend span').textContent = button.dataset.caption + '　' + button.dataset.credit;
        fitted = true;
        image.src = preview.src;
        dialog.showModal();
        layout();
    });
    image.addEventListener('load', layout);
    new ResizeObserver(layout).observe(stage);
    dialog.addEventListener('close', () => { pointer = null; image.removeAttribute('src'); });
    dialog.addEventListener('click', event => {
        switch (event.target.dataset.zoom) {
            case 'close': dialog.close(); break;
            case 'fit': fitted = true; layout(); break;
            case 'native': zoom(1); break;
            case 'out': zoom(scale / 1.3); break;
            case 'in': zoom(scale * 1.3); break;
        }
    });
    dialog.addEventListener('keydown', event => {
        switch (event.key) {
            case '+': case '=': zoom(scale * 1.25); break;
            case '-': zoom(scale / 1.25); break;
            case '0': fitted = true; layout(); break;
            case 'ArrowUp': y += 64; break;
            case 'ArrowDown': y -= 64; break;
            case 'ArrowLeft': x += 64; break;
            case 'ArrowRight': x -= 64; break;
            default: return;
        }
        event.preventDefault();
        paint();
    });
    stage.addEventListener('wheel', event => {
        event.preventDefault();
        zoom(scale * (event.deltaY < 0 ? 1.2 : 1 / 1.2), event);
    }, { passive: false });
    stage.addEventListener('dblclick', event => {
        if (fitted) zoom(Math.max(1, fit * 2), event);
        else { fitted = true; layout(); }
    });
    stage.addEventListener('pointerdown', event => {
        if (pointer || event.button !== 0) return;
        pointer = { id: event.pointerId, dx: x - event.clientX, dy: y - event.clientY };
        stage.setPointerCapture(event.pointerId);
    });
    stage.addEventListener('pointermove', event => {
        if (event.pointerId !== pointer?.id) return;
        x = event.clientX + pointer.dx;
        y = event.clientY + pointer.dy;
        paint();
    });
    stage.addEventListener('lostpointercapture', () => { pointer = null; });
})();
