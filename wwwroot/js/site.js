// Small shared interactions for the application layout.
document.addEventListener('DOMContentLoaded', function () {
    const toggle = document.querySelector('[data-sidebar-toggle]');
    const closeButtons = document.querySelectorAll('[data-sidebar-close]');
    const sidebar = document.querySelector('.app-sidebar');

    if (sidebar) {
        const scrollStorageKey = 'cms-sidebar-scroll';
        const savedScrollPosition = window.sessionStorage.getItem(scrollStorageKey);

        if (savedScrollPosition !== null) {
            const scrollPosition = Number(savedScrollPosition);
            if (Number.isFinite(scrollPosition)) {
                sidebar.scrollTop = scrollPosition;
            }
            window.sessionStorage.removeItem(scrollStorageKey);
        }

        const activeLink = sidebar.querySelector('.sidebar-link.active');
        if (activeLink) {
            const sidebarBounds = sidebar.getBoundingClientRect();
            const linkBounds = activeLink.getBoundingClientRect();

            if (linkBounds.top < sidebarBounds.top) {
                sidebar.scrollTop += linkBounds.top - sidebarBounds.top;
            } else if (linkBounds.bottom > sidebarBounds.bottom) {
                sidebar.scrollTop += linkBounds.bottom - sidebarBounds.bottom;
            }
        }

        sidebar.querySelectorAll('.sidebar-link').forEach(function (link) {
            link.addEventListener('click', function () {
                window.sessionStorage.setItem(scrollStorageKey, String(sidebar.scrollTop));
            });
        });
    }

    if (toggle) {
        toggle.addEventListener('click', function () {
            document.body.classList.toggle('sidebar-open');
        });
    }

    closeButtons.forEach(function (button) {
        button.addEventListener('click', function () {
            document.body.classList.remove('sidebar-open');
        });
    });

    document.querySelectorAll('[data-toggle-password]').forEach(function (button) {
        button.addEventListener('click', function () {
            const selector = button.getAttribute('data-toggle-password');
            const input = document.querySelector(selector);
            if (!input) return;

            const showing = input.type === 'text';
            input.type = showing ? 'password' : 'text';
            button.textContent = showing ? 'Show' : 'Hide';
            button.setAttribute('aria-pressed', String(!showing));
            button.setAttribute('aria-label', showing ? 'Show password' : 'Hide password');
        });
    });
});
