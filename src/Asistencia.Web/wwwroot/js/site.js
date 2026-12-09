// Formularios con data-titulo / data-texto: antes de enviarse abren una ventana que explica
// lo que va a pasar y pide un motivo obligatorio (se copia al campo "Motivo" del formulario).
(function () {
    var ventanaEl = document.getElementById('ventanaMotivo');
    if (!ventanaEl) return;
    var ventana = new bootstrap.Modal(ventanaEl);
    var campo = document.getElementById('ventanaMotivoTexto');
    var aviso = document.getElementById('ventanaAviso');
    var pendiente = null;

    document.addEventListener('submit', function (e) {
        var form = e.target;
        if (!form.hasAttribute('data-pedir-motivo') || form.dataset.confirmado === '1') return;
        e.preventDefault();
        pendiente = form;
        document.getElementById('ventanaTitulo').textContent = form.dataset.titulo || 'Confirmar';
        document.getElementById('ventanaTexto').textContent = form.dataset.texto || '';
        campo.value = '';
        aviso.classList.add('d-none');
        ventana.show();
    });
    ventanaEl.addEventListener('shown.bs.modal', function () { campo.focus(); });
    campo.addEventListener('keydown', function (e) { if (e.key === 'Enter') { e.preventDefault(); confirmar(); } });
    document.getElementById('ventanaConfirmar').addEventListener('click', confirmar);

    function confirmar() {
        if (!campo.value.trim()) { aviso.classList.remove('d-none'); campo.focus(); return; }
        pendiente.querySelector('input[name="Motivo"]').value = campo.value.trim();
        pendiente.dataset.confirmado = '1';
        ventana.hide();
        if (window.asisOcupado) window.asisOcupado(pendiente, pendiente.querySelector('button:not([type=button]), [type=submit]'));
        pendiente.submit();
    }
})();

// Reloj del menu: muestra la hora del servidor. Se calcula la diferencia con el reloj de la PC
// al cargar la pagina, asi la hora sigue siendo la del servidor aunque la PC este desfasada.
(function () {
    var reloj = document.getElementById('relojServidor');
    if (!reloj) return;
    var diferencia = Number(reloj.dataset.ms) - Date.now();
    var hora = reloj.querySelector('.hora');
    var fecha = reloj.querySelector('.fecha');
    var dias = ['domingo', 'lunes', 'martes', 'miércoles', 'jueves', 'viernes', 'sábado'];
    var meses = ['enero', 'febrero', 'marzo', 'abril', 'mayo', 'junio', 'julio', 'agosto', 'septiembre', 'octubre', 'noviembre', 'diciembre'];
    function dos(n) { return (n < 10 ? '0' : '') + n; }
    function actualizar() {
        // data-ms es la hora local del servidor contada como si fuera UTC: se leen los campos UTC.
        var d = new Date(Date.now() + diferencia);
        hora.textContent = dos(d.getUTCHours()) + ':' + dos(d.getUTCMinutes()) + ':' + dos(d.getUTCSeconds());
        fecha.textContent = dias[d.getUTCDay()] + ' ' + d.getUTCDate() + ' de ' + meses[d.getUTCMonth()];
    }
    actualizar();
    setInterval(actualizar, 1000);
})();

// "Volver" que lleva a la pantalla de la que se vino (dia, informe, vacaciones...) y no siempre a la misma.
// Cada pagina guarda su titulo; los enlaces con data-volver recuerdan (por pestaña) de donde se entro a esta pagina.
(function () {
    function guardar(k, v) { try { sessionStorage.setItem(k, v); } catch (e) { } }
    function leer(k) { try { return sessionStorage.getItem(k); } catch (e) { return null; } }
    var aqui = location.pathname;
    guardar('titulo:' + aqui, document.title.replace(/\s+-\s+[^-]+$/, ''));
    var links = document.querySelectorAll('a[data-volver]');
    if (!links.length) return;
    var clave = 'volver:' + aqui;
    var volviendo = leer('volviendo') === aqui;
    if (volviendo) guardar('volviendo', '');
    var ref = null;
    try { ref = document.referrer ? new URL(document.referrer) : null; } catch (e) { }
    if (!volviendo && ref && ref.origin === location.origin && ref.pathname !== aqui && !/^\/(Ingresar|Salir)/i.test(ref.pathname)) {
        // Si la pagina anterior "vuelve" a esta, es un regreso: no se pisa el origen guardado.
        var suVolver = leer('volver:' + ref.pathname);
        var esRegreso = suVolver && new URL(suVolver, location.origin).pathname === aqui;
        if (!esRegreso) guardar(clave, ref.pathname + ref.search);
    }
    var destino = leer(clave);
    if (!destino) return;
    var titulo = leer('titulo:' + new URL(destino, location.origin).pathname);
    links.forEach(function (a) {
        a.href = destino;
        // "Asistencia del día" -> "asistencia del día"; los nombres (en mayusculas) quedan como estan.
        if (titulo) a.innerHTML = '&larr; Volver a ' + (/^\p{Lu}\p{Ll}/u.test(titulo) ? titulo.charAt(0).toLowerCase() + titulo.slice(1) : 'la ficha de ' + titulo);
        a.addEventListener('click', function () { guardar('volviendo', new URL(destino, location.origin).pathname); });
    });
})();

// Avisos flotantes: el de "Listo" se va solo, el de error queda hasta cerrarlo.
(function () {
    function cerrar(aviso) {
        if (aviso.classList.contains('saliendo')) return;
        aviso.classList.add('saliendo');
        setTimeout(function () { aviso.remove(); }, 260);
    }
    document.querySelectorAll('.aviso').forEach(function (aviso) {
        aviso.querySelector('.aviso-cerrar').addEventListener('click', function () { cerrar(aviso); });
        var ms = Number(aviso.dataset.cerrarEn);
        if (!ms) return;
        var t = setTimeout(function () { cerrar(aviso); }, ms);
        // Si se pasa el mouse por encima, se queda para poder leerlo.
        aviso.addEventListener('mouseenter', function () { clearTimeout(t); });
        aviso.addEventListener('mouseleave', function () { t = setTimeout(function () { cerrar(aviso); }, 2000); });
    });
})();

// Al guardar: el boton muestra "Guardando..." y no se puede apretar dos veces; arriba aparece una barrita de carga.
(function () {
    var barra = document.createElement('div');
    barra.className = 'barra-carga';
    document.body.appendChild(barra);
    var tBarra;
    function cargando() {
        barra.classList.remove('activa'); void barra.offsetWidth; barra.classList.add('activa');
        clearTimeout(tBarra);
        tBarra = setTimeout(listo, 15000); // descargas: la pagina no cambia
    }
    function listo() { barra.classList.remove('activa'); }

    window.asisOcupado = function (form, boton) {
        cargando();
        if (!boton || boton.classList.contains('ocupado')) return;
        var texto = boton.dataset.ocupado || (form.method.toLowerCase() === 'get' ? 'Buscando…' : 'Guardando…');
        var original = boton.innerHTML;
        boton.dataset.textoOriginal = original;
        // Se deshabilita despues de armar el envio, para no perder el valor del boton apretado.
        setTimeout(function () {
            boton.classList.add('ocupado');
            boton.disabled = true;
            if (!boton.classList.contains('dropdown-item') && boton.offsetWidth > 60) {
                boton.style.minWidth = boton.offsetWidth + 'px';
                boton.innerHTML = '<span class="girando" aria-hidden="true"></span>' + texto;
            }
        }, 0);
        // Por si la respuesta es una descarga y la pagina no cambia.
        setTimeout(function () { liberar(boton); }, 15000);
    };
    function liberar(boton) {
        if (!boton.classList.contains('ocupado')) return;
        boton.classList.remove('ocupado'); boton.disabled = false; boton.style.minWidth = '';
        if (boton.dataset.textoOriginal != null) boton.innerHTML = boton.dataset.textoOriginal;
    }

    document.addEventListener('submit', function (e) {
        var form = e.target;
        if (e.defaultPrevented || form.target === '_blank' || form.hasAttribute('data-sin-espera')) return;
        window.asisOcupado(form, e.submitter);
    });
    document.addEventListener('click', function (e) {
        var a = e.target.closest && e.target.closest('a[href]');
        if (!a || e.defaultPrevented || e.button !== 0 || e.ctrlKey || e.metaKey || e.shiftKey || e.altKey) return;
        if (a.target === '_blank' || a.hasAttribute('download') || a.hasAttribute('data-bs-toggle')) return;
        var url;
        try { url = new URL(a.href, location.href); } catch (err) { return; }
        if (url.origin !== location.origin || /handler=/i.test(url.search)) return;
        if (url.pathname === location.pathname && url.search === location.search && url.hash) return;
        cargando();
    });
    // Al volver con "Atras" la pagina sale de la memoria del navegador: se limpia el estado.
    window.addEventListener('pageshow', function (e) {
        listo();
        if (e.persisted) document.querySelectorAll('.ocupado').forEach(liberar);
    });
})();

// Tema: automatico (el de la PC) -> claro -> oscuro. Se recuerda en esta PC.
(function () {
    var boton = document.getElementById('botonTema');
    var nombres = { auto: 'automático (como la PC)', claro: 'claro', oscuro: 'oscuro' };
    function elegido() { try { return localStorage.getItem('tema') || 'auto'; } catch (e) { return 'auto'; } }
    function aplicar(t) {
        var oscuro = t === 'oscuro' || (t === 'auto' && window.matchMedia && matchMedia('(prefers-color-scheme: dark)').matches);
        document.documentElement.setAttribute('data-tema', oscuro ? 'oscuro' : 'claro');
        document.documentElement.setAttribute('data-bs-theme', oscuro ? 'dark' : 'light');
        if (boton) boton.title = 'Tema: ' + nombres[t] + '. Tocá para cambiar.';
    }
    aplicar(elegido());
    if (window.matchMedia) matchMedia('(prefers-color-scheme: dark)').addEventListener('change', function () { if (elegido() === 'auto') aplicar('auto'); });
    if (!boton) return;
    boton.addEventListener('click', function () {
        var siguiente = { auto: 'claro', claro: 'oscuro', oscuro: 'auto' }[elegido()];
        try { localStorage.setItem('tema', siguiente); } catch (e) { }
        aplicar(siguiente);
    });
})();

// Menu en el celular: se abre de costado, con un velo que lo cierra al tocar afuera.
(function () {
    var boton = document.getElementById('abrirMenu'), menu = document.getElementById('menuLateral'), velo = document.getElementById('veloMenu');
    if (!boton || !menu || !velo) return;
    function poner(abierto) {
        menu.classList.toggle('abierto', abierto);
        velo.hidden = !abierto;
        boton.setAttribute('aria-expanded', abierto ? 'true' : 'false');
        document.body.style.overflow = abierto ? 'hidden' : '';
    }
    boton.addEventListener('click', function () { poner(!menu.classList.contains('abierto')); });
    velo.addEventListener('click', function () { poner(false); });
    document.addEventListener('keydown', function (e) { if (e.key === 'Escape') poner(false); });
    menu.addEventListener('click', function (e) { if (e.target.closest('nav a')) poner(false); });
})();

// Fotos de empleados: doble clic para verla grande (ficha y lista de empleados).
(function () {
    var modal;
    function abrir(url, titulo) {
        if (!modal) {
            modal = document.createElement('div');
            modal.className = 'modal fade'; modal.tabIndex = -1; modal.setAttribute('aria-hidden', 'true');
            modal.innerHTML = '<div class="modal-dialog modal-dialog-centered foto-grande-dialogo"><div class="modal-content">' +
                '<div class="modal-header py-2"><div class="modal-title fw-semibold"></div>' +
                '<button type="button" class="btn-close" data-bs-dismiss="modal" aria-label="Cerrar"></button></div>' +
                '<img class="foto-grande" alt="" /></div></div>';
            document.body.appendChild(modal);
        }
        modal.querySelector('.modal-title').textContent = titulo || '';
        var img = modal.querySelector('img'); img.src = url; img.alt = 'Foto de ' + (titulo || 'la persona');
        bootstrap.Modal.getOrCreateInstance(modal).show();
    }
    document.addEventListener('dblclick', function (e) {
        var f = e.target.closest('[data-foto-grande]');
        if (!f) return;
        e.preventDefault();
        abrir(f.getAttribute('data-foto-grande'), f.getAttribute('data-foto-titulo'));
    });
})();

// Foto del empleado desde la ficha: camara del celular (o en vivo en la PC con HTTPS) o un archivo. Se recorta cuadrada y se
// achica antes de subirla (las del celular pesan varios MB): asi entra en el limite y se ve igual en todos lados.
(function () {
    var LADO = 720;
    function recortar(fuente, ancho, alto) {
        var c = document.createElement('canvas'); c.width = LADO; c.height = LADO;
        var m = Math.min(ancho, alto);
        c.getContext('2d').drawImage(fuente, (ancho - m) / 2, (alto - m) / 2, m, m, 0, 0, LADO, LADO);
        return c;
    }
    function subir(form, canvas) {
        canvas.toBlob(function (blob) {
            var dt = new DataTransfer();
            dt.items.add(new File([blob], 'foto.jpg', { type: 'image/jpeg' }));
            var real = form.querySelector('input[name="foto"]');
            real.files = dt.files;
            form.requestSubmit();
        }, 'image/jpeg', 0.85);
    }
    function desdeArchivo(form, archivo) {
        if (!archivo) return;
        var url = URL.createObjectURL(archivo), img = new Image();
        img.onload = function () { URL.revokeObjectURL(url); subir(form, recortar(img, img.naturalWidth, img.naturalHeight)); };
        img.onerror = function () { URL.revokeObjectURL(url); alert('No se pudo leer la imagen. Probá con una foto JPG o PNG.'); };
        img.src = url;
    }

    var modal, flujo, formActual, canvasTomado;
    function cerrarFlujo() { if (flujo) { flujo.getTracks().forEach(function (t) { t.stop(); }); flujo = null; } }
    function enVivo(form) {
        formActual = form;
        if (!modal) {
            modal = document.createElement('div');
            modal.className = 'modal fade'; modal.tabIndex = -1; modal.setAttribute('aria-hidden', 'true');
            modal.innerHTML = '<div class="modal-dialog modal-dialog-centered foto-grande-dialogo"><div class="modal-content">' +
                '<div class="modal-header py-2"><div class="modal-title fw-semibold"></div>' +
                '<button type="button" class="btn-close" data-bs-dismiss="modal" aria-label="Cerrar"></button></div>' +
                '<div class="modal-body"><div class="camara-cuadro"><video autoplay playsinline muted></video><img alt="" class="d-none" /><div class="guia"></div></div>' +
                '<div class="ayuda mt-2" data-aviso>Encuadrá la cara dentro del círculo.</div></div>' +
                '<div class="modal-footer"><button type="button" class="btn btn-outline-secondary d-none" data-repetir>Repetir</button>' +
                '<button type="button" class="btn btn-primary" data-sacar>Sacar la foto</button>' +
                '<button type="button" class="btn btn-success d-none" data-guardar>Guardar</button></div></div></div>';
            document.body.appendChild(modal);
            var video = modal.querySelector('video'), img = modal.querySelector('img');
            var sacar = modal.querySelector('[data-sacar]'), repetir = modal.querySelector('[data-repetir]'), guardar = modal.querySelector('[data-guardar]');
            function modo(tomada) {
                video.classList.toggle('d-none', tomada); img.classList.toggle('d-none', !tomada);
                sacar.classList.toggle('d-none', tomada); repetir.classList.toggle('d-none', !tomada); guardar.classList.toggle('d-none', !tomada);
                modal.querySelector('.guia').classList.toggle('d-none', tomada);
            }
            sacar.addEventListener('click', function () {
                if (!video.videoWidth) return;
                canvasTomado = recortar(video, video.videoWidth, video.videoHeight);
                img.src = canvasTomado.toDataURL('image/jpeg', 0.85);
                modo(true);
            });
            repetir.addEventListener('click', function () { modo(false); });
            guardar.addEventListener('click', function () {
                guardar.disabled = true; guardar.textContent = 'Guardando…';
                cerrarFlujo(); subir(formActual, canvasTomado);
            });
            modal.addEventListener('hidden.bs.modal', function () { cerrarFlujo(); modo(false); });
            modal.modo = modo;
        }
        modal.querySelector('.modal-title').textContent = form.getAttribute('data-foto-titulo') || 'Foto';
        modal.modo(false);
        var aviso = modal.querySelector('[data-aviso]');
        aviso.textContent = 'Encuadrá la cara dentro del círculo.';
        bootstrap.Modal.getOrCreateInstance(modal).show();
        navigator.mediaDevices.getUserMedia({ video: { facingMode: 'user', width: { ideal: 1280 }, height: { ideal: 1280 } }, audio: false })
            .then(function (s) { flujo = s; modal.querySelector('video').srcObject = s; })
            .catch(function () { aviso.textContent = 'No se pudo abrir la cámara: revisá que el navegador tenga permiso para usarla, o subí una foto guardada.'; });
    }

    document.addEventListener('click', function (e) {
        var form = e.target.closest('[data-foto-form]');
        if (!form) return;
        if (e.target.closest('[data-foto-archivo]')) form.querySelector('[data-foto-elegir]').click();
        else if (e.target.closest('[data-foto-camara]')) {
            // La camara en vivo solo anda con HTTPS; sin HTTPS, el celular o la tablet abren su propia camara.
            if (window.isSecureContext && navigator.mediaDevices && navigator.mediaDevices.getUserMedia) enVivo(form);
            else form.querySelector('[data-foto-captura]').click();
        }
    });
    document.addEventListener('change', function (e) {
        var input = e.target.closest('[data-foto-captura], [data-foto-elegir]');
        if (input) desdeArchivo(input.closest('[data-foto-form]'), input.files && input.files[0]);
    });
})();
