
document.addEventListener('DOMContentLoaded', () => {
    'use strict';

    const picker = document.querySelector('[data-product-picker]');

    if (!picker) return;

    const select = picker.querySelector('select[name="idProducto"]');
    const trigger = picker.querySelector('.product-picker-trigger');
    const menu = picker.querySelector('.product-picker-menu');
    const search = picker.querySelector('.product-picker-search');
    const optionsContainer = picker.querySelector('.product-picker-options');
    const current = picker.querySelector('.product-picker-current');
    const emptyMessage = picker.querySelector('.product-picker-empty');

    if (
        !select ||
        !trigger ||
        !menu ||
        !search ||
        !optionsContainer ||
        !current
    ) {
        return;
    }

    let filteredOptions = [];
    let activeIndex = -1;

    const originalOptions = Array.from(select.options).map(option => ({
        value: option.value,
        text: option.textContent.trim(),
        disabled: option.disabled
    }));

    function getSelectedOption() {
        return select.options[select.selectedIndex];
    }

    function updateCurrent() {
        const selected = getSelectedOption();

        current.textContent = selected
            ? selected.textContent.trim()
            : 'Todos los productos';
    }

    function openMenu() {
        menu.hidden = false;
        trigger.setAttribute('aria-expanded', 'true');

        search.value = '';
        renderOptions();

        search.focus();
    }

    function closeMenu(returnFocus = false) {
        menu.hidden = true;
        trigger.setAttribute('aria-expanded', 'false');
        activeIndex = -1;

        if (returnFocus) {
            trigger.focus();
        }
    }

    function selectOption(option) {
        if (!option || option.disabled) return;

        select.value = option.value;

        select.dispatchEvent(
            new Event('change', { bubbles: true })
        );

        updateCurrent();
        closeMenu(true);
    }

    function renderOptions() {
        const query = search.value
            .trim()
            .toLocaleLowerCase('es');

        filteredOptions = originalOptions.filter(option =>
            option.text.toLocaleLowerCase('es').includes(query)
        );

        optionsContainer.replaceChildren();
        activeIndex = -1;

        filteredOptions.forEach((option, index) => {
            const button = document.createElement('button');

            button.type = 'button';
            button.className = 'product-picker-option';
            button.textContent = option.text;

            button.setAttribute('role', 'option');

            const isSelected = option.value === select.value;

            button.setAttribute(
                'aria-selected',
                String(isSelected)
            );

            if (isSelected) {
                button.classList.add('is-selected');
            }

            if (option.disabled) {
                button.disabled = true;
            }

            button.addEventListener('click', () => {
                selectOption(option);
            });

            button.addEventListener('mouseenter', () => {
                activeIndex = index;
                updateActiveOption();
            });

            optionsContainer.appendChild(button);
        });

        if (emptyMessage) {
            emptyMessage.hidden = filteredOptions.length > 0;
        }
    }

    function updateActiveOption() {
        const buttons = Array.from(
            optionsContainer.querySelectorAll(
                '.product-picker-option'
            )
        );

        buttons.forEach((button, index) => {
            button.classList.toggle(
                'is-active',
                index === activeIndex
            );
        });

        const activeButton = buttons[activeIndex];

        if (activeButton) {
            activeButton.scrollIntoView({
                block: 'nearest'
            });
        }
    }

    function moveSelection(direction) {
        if (filteredOptions.length === 0) return;

        let nextIndex = activeIndex + direction;

        if (nextIndex < 0) {
            nextIndex = filteredOptions.length - 1;
        }

        if (nextIndex >= filteredOptions.length) {
            nextIndex = 0;
        }

        activeIndex = nextIndex;
        updateActiveOption();
    }

    trigger.addEventListener('click', () => {
        if (menu.hidden) {
            openMenu();
        } else {
            closeMenu();
        }
    });

    search.addEventListener('input', renderOptions);

    search.addEventListener('keydown', event => {
        if (event.key === 'ArrowDown') {
            event.preventDefault();
            moveSelection(1);
        }

        if (event.key === 'ArrowUp') {
            event.preventDefault();
            moveSelection(-1);
        }

        if (event.key === 'Enter') {
            event.preventDefault();

            if (activeIndex >= 0) {
                selectOption(filteredOptions[activeIndex]);
            }
        }

        if (event.key === 'Escape') {
            event.preventDefault();
            closeMenu(true);
        }
    });

    trigger.addEventListener('keydown', event => {
        if (
            event.key === 'ArrowDown' ||
            event.key === 'Enter' ||
            event.key === ' '
        ) {
            event.preventDefault();

            if (menu.hidden) {
                openMenu();
            }
        }
    });

    document.addEventListener('click', event => {
        if (!picker.contains(event.target)) {
            closeMenu();
        }
    });

    select.addEventListener('change', updateCurrent);

    updateCurrent();

    // Estado inicial del menú.
    menu.hidden = true;
    trigger.setAttribute('aria-expanded', 'false');
});
