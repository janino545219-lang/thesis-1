/* Farmacia Smart — Global UI Microinteractions, Toast Notifications & SPA Navigation */
(function () {
    'use strict';

    window.fsToast = function (message, variant) {
        variant = variant || 'success';
        var container = document.getElementById('fsToastContainer');
        if (!container) {
            container = document.createElement('div');
            container.id = 'fsToastContainer';
            container.className = 'toast-container position-fixed bottom-0 end-0 p-3';
            container.style.zIndex = '1090';
            document.body.appendChild(container);
        }

        var bgClass = variant === 'error' ? 'text-bg-danger'
            : variant === 'warning' ? 'text-bg-warning'
            : 'text-bg-success';

        var toastEl = document.createElement('div');
        toastEl.className = 'toast align-items-center border-0 shadow-lg ' + bgClass;
        toastEl.setAttribute('role', 'status');
        toastEl.setAttribute('aria-live', 'polite');
        toastEl.setAttribute('aria-atomic', 'true');
        toastEl.innerHTML =
            '<div class="d-flex">' +
                '<div class="toast-body fw-medium"></div>' +
                '<button type="button" class="btn-close btn-close-white me-2 m-auto" data-bs-dismiss="toast" aria-label="Close"></button>' +
            '</div>';
        toastEl.querySelector('.toast-body').textContent = message;
        container.appendChild(toastEl);

        if (window.bootstrap && window.bootstrap.Toast) {
            var toast = new window.bootstrap.Toast(toastEl, { delay: 4000 });
            toastEl.addEventListener('hidden.bs.toast', function () {
                toastEl.remove();
            });
            toast.show();
        }
    };

    // Prevent duplicate form submissions
    document.addEventListener('submit', function (e) {
        var form = e.target;
        if (!form || form.dataset.submitting === '1') {
            if (form && form.dataset.submitting === '1') e.preventDefault();
            return;
        }
        var submitBtn = form.querySelector('button[type="submit"]:not([data-allow-multi])');
        if (submitBtn) {
            form.dataset.submitting = '1';
            submitBtn.disabled = true;
            setTimeout(function () {
                form.dataset.submitting = '0';
                submitBtn.disabled = false;
            }, 6000);
        }
    });

    // SPA Navigation within .app-shell
    var mainContent = document.querySelector('main.app-content');
    if (!mainContent || !window.history || !window.fetch) return;

    function updateActiveSidebar(url) {
        var path = new URL(url, window.location.origin).pathname.toLowerCase();
        document.querySelectorAll('.app-sidebar-nav .nav-link').forEach(function (link) {
            var href = link.getAttribute('href');
            if (!href) return;
            var linkPath = new URL(href, window.location.origin).pathname.toLowerCase();
            link.classList.toggle('active', linkPath === path);
        });
    }

    async function spaNavigate(url, pushState) {
        mainContent.style.opacity = '0.6';
        try {
            var resp = await fetch(url, { headers: { 'X-Requested-With': 'XMLHttpRequest' }, credentials: 'same-origin' });
            if (resp.redirected) {
                window.location.href = resp.url;
                return;
            }
            if (!resp.ok) {
                window.location.href = url;
                return;
            }
            var html = await resp.text();
            var doc = new DOMParser().parseFromString(html, 'text/html');
            var newMain = doc.querySelector('main.app-content');
            if (!newMain) {
                window.location.href = url;
                return;
            }
            mainContent.innerHTML = newMain.innerHTML;
            document.title = doc.title || document.title;

            var newTopbarTitle = doc.querySelector('.app-topbar-title');
            var curTopbarTitle = document.querySelector('.app-topbar-title');
            if (newTopbarTitle && curTopbarTitle) {
                curTopbarTitle.textContent = newTopbarTitle.textContent;
            }

            if (pushState) {
                window.history.pushState({ spaUrl: url }, '', url);
            }
            updateActiveSidebar(url);
            window.scrollTo({ top: 0, behavior: 'instant' });
        } catch (err) {
            window.location.href = url;
        } finally {
            mainContent.style.opacity = '1';
        }
    }

    document.addEventListener('click', function (e) {
        var link = e.target.closest('a[href]');
        if (!link) return;
        if (link.target || link.hasAttribute('download') || link.hasAttribute('data-no-spa')) return;
        var href = link.getAttribute('href');
        if (!href || href.startsWith('#') || href.startsWith('mailto:') || href.startsWith('javascript:')) return;
        var url = new URL(link.href, window.location.origin);
        if (url.origin !== window.location.origin) return;
        if (url.pathname.toLowerCase().includes('/account/')) return;
        if (link.closest('.app-sidebar-nav') || link.closest('main.app-content')) {
            e.preventDefault();
            spaNavigate(url.href, true);
        }
    });

    window.addEventListener('popstate', function () {
        spaNavigate(window.location.href, false);
    });
})();
