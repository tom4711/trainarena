/*
 * Quiz editor: shows the fields that belong to the chosen question type and asks before deleting.
 * Hidden fields are disabled, so the browser neither checks nor sends them.
 */
(function () {
  const labels = ['A', 'B', 'C', 'D', 'E', 'F'];

  function wireQuestionForm(root) {
    const kindSelect = root.querySelector('select[name="displayKind"]');
    const mcBlock = root.querySelector('.js-mc-options');
    const tfBlock = root.querySelector('.js-tf-options');
    const correctSelect = root.querySelector('.js-correct-select');
    const correctLabel = correctSelect ? correctSelect.closest('.q-correct') : null;
    const multiBlock = root.querySelector('.js-multi-correct');
    const orderHint = root.querySelector('.js-order-hint');
    const textHint = root.querySelector('.js-text-hint');
    const pollHint = root.querySelector('.js-poll-hint');
    const ignoreCase = root.querySelector('.js-ignore-case');
    const wordCloudHint = root.querySelector('.js-wordcloud-hint');
    const estimateFields = root.querySelector('.js-estimate-fields');
    if (!kindSelect || !mcBlock || !tfBlock) {
      return;
    }

    function mcInputs() {
      return Array.from(mcBlock.querySelectorAll('.mc-option'));
    }

    function filledMcCount() {
      const inputs = mcInputs();
      let count = 0;
      for (const inp of inputs) {
        if (!inp.value.trim()) break;
        count++;
      }
      return count;
    }

    function refreshCorrectSelect() {
      const count = Math.max(2, filledMcCount());
      if (multiBlock) {
        multiBlock.querySelectorAll('label[data-slot]').forEach(function (label) {
          const visible = Number(label.dataset.slot) < count;
          label.hidden = !visible;
          const box = label.querySelector('input');
          if (!visible && box) box.checked = false;
        });
      }
      if (!correctSelect) {
        return;
      }
      const prev = correctSelect.value;
      correctSelect.innerHTML = '';
      for (let i = 0; i < count && i < labels.length; i++) {
        const opt = document.createElement('option');
        opt.value = String(i);
        opt.textContent = labels[i];
        correctSelect.appendChild(opt);
      }
      if (prev && correctSelect.querySelector('option[value="' + prev + '"]')) {
        correctSelect.value = prev;
      }
    }

    function setMode() {
      const tf = kindSelect.value === 'TrueFalse';
      const multi = kindSelect.value === 'MultiSelect';
      const order = kindSelect.value === 'Ordering';
      const text = kindSelect.value === 'Text';
      const poll = kindSelect.value === 'Poll';
      const cloud = kindSelect.value === 'WordCloud';
      const estimate = kindSelect.value === 'Estimate';
      const noOptions = tf || cloud || estimate;
      mcBlock.hidden = noOptions;
      tfBlock.hidden = !tf;
      mcInputs().forEach(function (inp, i) {
        inp.disabled = noOptions;
        inp.required = !noOptions && (text
          ? i === 0
          : inp.dataset.requiredMc === 'true' || (order && i < 3));
      });
      if (correctSelect) {
        correctSelect.disabled = tf || multi || order || text || poll || cloud || estimate;
      }
      if (correctLabel) {
        correctLabel.hidden = multi || order || text || poll || estimate;
      }
      if (orderHint) {
        orderHint.hidden = !order;
      }
      if (textHint) textHint.hidden = !text;
      if (pollHint) pollHint.hidden = !poll;
      if (wordCloudHint) wordCloudHint.hidden = !cloud;
      if (estimateFields) {
        estimateFields.hidden = !estimate;
        estimateFields.querySelectorAll('input').forEach(function (inp) {
          inp.disabled = !estimate;
          inp.required = estimate && inp.name !== 'estimateUnit';
        });
      }
      if (ignoreCase) {
        ignoreCase.hidden = !text;
        ignoreCase.querySelector('input').disabled = !text;
      }
      if (multiBlock) {
        multiBlock.hidden = !multi;
        multiBlock.querySelectorAll('input').forEach(function (box) {
          box.disabled = !multi;
        });
      }
      tfBlock.querySelectorAll('input[type="radio"]').forEach(function (r) {
        r.disabled = !tf;
      });
    }

    kindSelect.addEventListener('change', setMode);
    mcInputs().forEach(function (inp) {
      inp.addEventListener('input', refreshCorrectSelect);
    });
    setMode();
    refreshCorrectSelect();
  }

  const search = document.getElementById('quiz-search');
  if (search) {
    const rows = Array.from(document.querySelectorAll('.quiz-row'), (row) => ({
      row,
      terms: Array.from(row.querySelectorAll('.quiz-row-title, .tag-chip'), (el) => el.textContent)
        .join(' ').toLocaleLowerCase('de'),
    }));
    const filter = () => {
      const term = search.value.trim().toLocaleLowerCase('de');
      let count = 0;
      for (const { row, terms } of rows) {
        row.hidden = !terms.includes(term);
        if (!row.hidden) count++;
      }
      document.getElementById('quiz-count').textContent = String(count);
      document.getElementById('no-quizzes').hidden = count !== 0;
    };
    search.addEventListener('input', filter);
    filter();
  }

  document.querySelectorAll('[data-confirm]').forEach(function (form) {
    form.addEventListener('submit', function (event) {
      if (!window.confirm(form.dataset.confirm)) {
        event.preventDefault();
      }
    });
  });
  document.querySelectorAll('[data-question-form]').forEach(function (form) {
    wireQuestionForm(form);
  });
})();
