// Funções do AdminPortal chamadas por interop. Arquivo servido de 'self': nada de script inline (CSP, ADR-0057).
window.seccoAdmin = {
    // Copia o texto do próprio elemento: o valor (um secret, por exemplo) não precisa passar pela interop.
    copyText: function (element) {
        return navigator.clipboard.writeText(element.textContent.trim());
    }
};
