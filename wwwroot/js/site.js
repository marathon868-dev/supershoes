(() => {
  "use strict";

  const debounce = (fn, delay) => {
    let timer;
    return (...args) => {
      clearTimeout(timer);
      timer = setTimeout(() => fn(...args), delay);
    };
  };

  /* ---------- Toasts ---------- */
  document.querySelectorAll("[data-toast]").forEach((toast) => {
    setTimeout(() => {
      toast.style.transition = "opacity .25s ease, transform .25s ease";
      toast.style.opacity = "0";
      toast.style.transform = "translateY(-8px)";
      setTimeout(() => toast.remove(), 300);
    }, 4200);
  });

  /* ---------- Numeric-only fields ---------- */
  document.querySelectorAll("[data-numeric]").forEach((input) => {
    input.addEventListener("input", () => {
      const cleaned = input.value.replace(/[^\d]/g, "");
      if (cleaned !== input.value) input.value = cleaned;
    });
    input.addEventListener("keydown", (event) => {
      if (["e", "E", "+", "-", ".", ","].includes(event.key)) event.preventDefault();
    });
  });

  /* ---------- Decimal fields (price) ---------- */
  document.querySelectorAll("[data-decimal]").forEach((input) => {
    input.addEventListener("input", () => {
      const cleaned = input.value.replace(/[^\d.,]/g, "").replace(/,/g, ".");
      if (cleaned !== input.value) input.value = cleaned;
    });
    input.addEventListener("keydown", (event) => {
      if (["e", "E", "+", "-"].includes(event.key)) event.preventDefault();
    });
  });

  /* ---------- Catalog live filtering ---------- */
  const catalogSection = document.getElementById("catalogSection");
  const filterForm = document.getElementById("filterForm");
  const results = document.getElementById("catalogResults");
  const loader = document.getElementById("catalogLoader");
  const sortSelect = document.getElementById("sortSelect");
  const globalSearch = document.getElementById("globalSearch");
  const globalSearchMobile = document.getElementById("globalSearchMobile");
  const filterQuery = document.getElementById("filterQuery");
  let activeController = null;

  const buildParams = () => {
    const params = new URLSearchParams();
    const q = (globalSearch?.value || globalSearchMobile?.value || filterQuery?.value || "").trim();
    if (q) params.set("q", q);

    const category = filterForm?.querySelector('input[name="category"]:checked')?.value;
    if (category) params.set("category", category);

    filterForm?.querySelectorAll('input[name="brand"]:checked').forEach((box) => {
      params.append("brand", box.value);
    });

    const minPrice = filterForm?.querySelector('input[name="minPrice"]')?.value;
    const maxPrice = filterForm?.querySelector('input[name="maxPrice"]')?.value;
    if (minPrice) params.set("minPrice", minPrice);
    if (maxPrice) params.set("maxPrice", maxPrice);

    params.set("sort", sortSelect?.value || "popular");

    if (catalogSection?.dataset.sale === "true") params.set("sale", "true");
    return params;
  };

  const updateBrowserUrl = (params) => {
    const isSale = catalogSection?.dataset.sale === "true";
    const path = isSale ? "/Home/Sale" : "/";
    const query = params.toString();
    const url = query ? `${path}?${query}` : path;
    window.history.replaceState({}, "", url);
  };

  const refreshCatalog = async () => {
    if (!catalogSection || !results) return;

    if (filterQuery && globalSearch) filterQuery.value = globalSearch.value;
    if (filterQuery && globalSearchMobile && !globalSearch) filterQuery.value = globalSearchMobile.value;

    const params = buildParams();
    activeController?.abort();
    activeController = new AbortController();

    loader?.classList.remove("hidden");
    loader?.classList.add("flex");
    results.style.opacity = "0.45";

    try {
      const response = await fetch(`/Home/Filter?${params.toString()}`, {
        signal: activeController.signal,
        headers: { "X-Requested-With": "XMLHttpRequest" }
      });

      if (!response.ok) throw new Error("filter failed");
      results.innerHTML = await response.text();
      updateBrowserUrl(params);
    } catch (error) {
      if (error.name !== "AbortError") {
        results.innerHTML = `
          <div class="alert-error mt-5">
            <svg class="icon icon-sm"><use href="#i-alert"></use></svg>
            Не удалось обновить каталог. Проверьте соединение и попробуйте ещё раз.
          </div>`;
      }
    } finally {
      loader?.classList.add("hidden");
      loader?.classList.remove("flex");
      results.style.opacity = "";
    }
  };

  const debouncedRefresh = debounce(refreshCatalog, 380);

  if (filterForm) {
    filterForm.addEventListener("submit", (event) => {
      if (!catalogSection) return;
      event.preventDefault();
      refreshCatalog();
    });

    filterForm.addEventListener("change", (event) => {
      if (event.target.matches('input[name="category"], input[name="brand"], input[name="minPrice"], input[name="maxPrice"]')) {
        refreshCatalog();
      }
    });

    filterForm.addEventListener("input", (event) => {
      if (event.target.matches('input[name="minPrice"], input[name="maxPrice"]')) {
        debouncedRefresh();
      }
    });
  }

  sortSelect?.addEventListener("change", refreshCatalog);

  const onSearchInput = (event) => {
    if (filterQuery) filterQuery.value = event.target.value;
    if (globalSearch && event.target !== globalSearch) globalSearch.value = event.target.value;
    if (globalSearchMobile && event.target !== globalSearchMobile) globalSearchMobile.value = event.target.value;

    if (catalogSection) debouncedRefresh();
  };

  globalSearch?.addEventListener("input", onSearchInput);
  globalSearchMobile?.addEventListener("input", onSearchInput);

  document.getElementById("searchForm")?.addEventListener("submit", (event) => {
    if (!catalogSection) return;
    event.preventDefault();
    refreshCatalog();
  });

  /* ---------- Product page quantity ---------- */
  const quantityInput = document.getElementById("quantityInput");
  const maxQuantity = Number(quantityInput?.max || 10);
  document.querySelectorAll("[data-qty-step]").forEach((button) => {
    button.addEventListener("click", () => {
      if (!quantityInput) return;
      const step = Number(button.dataset.qtyStep || 0);
      const next = Math.min(maxQuantity, Math.max(1, Number(quantityInput.value || 1) + step));
      quantityInput.value = String(next);
    });
  });

  /* ---------- Login demo accounts ---------- */
  document.querySelectorAll("[data-demo-login]").forEach((button) => {
    button.addEventListener("click", () => {
      const input = document.getElementById("Login");
      if (!input) return;
      input.value = button.dataset.demoLogin || "";
      input.focus();
      input.dispatchEvent(new Event("input", { bubbles: true }));
    });
  });

  /* ---------- Admin order rows ---------- */
  const orderItems = document.getElementById("orderItems");
  const addOrderItem = document.getElementById("addOrderItem");
  const orderTemplate = document.getElementById("orderItemTemplate");
  const productDataEl = document.getElementById("productData");

  const reindexOrderRows = () => {
    orderItems?.querySelectorAll("[data-order-row]").forEach((row, index) => {
      row.querySelectorAll("[data-field]").forEach((field) => {
        field.name = `Items[${index}].${field.dataset.field}`;
      });
      const label = row.querySelector("[data-row-number]");
      if (label) label.textContent = String(index + 1);
    });
  };

  const fillSizes = (row, selectedSize) => {
    if (!productDataEl) return;
    const products = JSON.parse(productDataEl.textContent || "[]");
    const productSelect = row.querySelector('[data-field="ProductId"]');
    const sizeSelect = row.querySelector('[data-field="Size"]');
    if (!productSelect || !sizeSelect) return;

    const product = products.find((item) => String(item.id) === String(productSelect.value));
    sizeSelect.innerHTML = "";

    if (!product || !product.variants?.length) {
      sizeSelect.innerHTML = '<option value="">Нет размеров</option>';
      return;
    }

    product.variants
      .filter((variant) => variant.stock > 0)
      .forEach((variant) => {
        const option = document.createElement("option");
        option.value = String(variant.size);
        option.textContent = `${variant.size} · ${variant.stock} шт.`;
        if (String(variant.size) === String(selectedSize)) option.selected = true;
        sizeSelect.appendChild(option);
      });

    if (!sizeSelect.options.length) {
      sizeSelect.innerHTML = '<option value="">Нет в наличии</option>';
    }
  };

  const bindOrderRow = (row) => {
    const productSelect = row.querySelector('[data-field="ProductId"]');
    productSelect?.addEventListener("change", () => fillSizes(row, null));
    row.querySelector("[data-remove-row]")?.addEventListener("click", () => {
      if (!orderItems) return;
      if (orderItems.querySelectorAll("[data-order-row]").length <= 1) return;
      row.remove();
      reindexOrderRows();
    });
    fillSizes(row, row.querySelector('[data-field="Size"]')?.value);
  };

  orderItems?.querySelectorAll("[data-order-row]").forEach(bindOrderRow);
  reindexOrderRows();

  addOrderItem?.addEventListener("click", () => {
    if (!orderItems || !orderTemplate) return;
    const fragment = orderTemplate.content.cloneNode(true);
    const row = fragment.querySelector("[data-order-row]");
    orderItems.appendChild(fragment);
    reindexOrderRows();
    bindOrderRow(row);
  });

  /* ---------- Admin customer prefill ---------- */
  const userSelect = document.getElementById("UserId");
  userSelect?.addEventListener("change", () => {
    const option = userSelect.selectedOptions[0];
    if (!option) return;
    const name = document.getElementById("CustomerName");
    const phone = document.getElementById("Phone");
    const email = document.getElementById("Email");
    if (name && !name.value) name.value = option.dataset.fullname || "";
    if (phone && !phone.value) phone.value = option.dataset.phone || "";
    if (email && !email.value) email.value = option.dataset.email || "";
  });
})();