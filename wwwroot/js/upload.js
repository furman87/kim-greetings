const form = document.querySelector('#greeting-form');

if (form) {
    const video = document.querySelector('#Video');
    const button = document.querySelector('#submit-button');
    const error = document.querySelector('#upload-error');
    const progress = document.querySelector('#upload-progress');
    const bar = document.querySelector('#progress-bar');
    const label = document.querySelector('#progress-label');

    function showError(message) {
        progress.hidden = true;
        button.disabled = false;
        button.textContent = 'Upload video';
        error.textContent = message;
        error.hidden = false;
    }

    video.addEventListener('change', () => {
        error.hidden = true;
    });

    form.addEventListener('submit', event => {
        event.preventDefault();
        if (button.disabled) {
            return;
        }

        const file = video.files[0];
        if (file.size > Number(video.dataset.maxBytes)) {
            showError('This clip is over 250 MB. Try trimming it on your phone, then select it again.');
            return;
        }

        const upload = new XMLHttpRequest();
        const body = new FormData(form);
        upload.open('POST', form.action);
        upload.setRequestHeader('Accept', 'application/json');
        upload.responseType = 'json';

        upload.upload.addEventListener('progress', event => {
            if (event.lengthComputable) {
                bar.value = Math.round(100 * event.loaded / event.total);
            }
        });
        upload.upload.addEventListener('load', () => {
            bar.removeAttribute('value');
            label.textContent = 'Saving your video…';
        });
        upload.addEventListener('load', () => {
            if (upload.status === 200 && upload.response?.received) {
                const success = document.querySelector('#upload-success');
                document.querySelector('#upload-content').hidden = true;
                success.closest('section').setAttribute('aria-labelledby', 'success-title');
                success.hidden = false;
                document.querySelector('#success-title').focus();
                return;
            }

            const messages = {
                400: 'The form expired. Refresh this page, then choose your video and try again.',
                404: 'Open the invitation link again before uploading.',
                413: 'This clip is too large. Try trimming it on your phone, then select it again.',
                429: 'Several friends are uploading right now. Give it a moment and try again.'
            };
            showError(upload.response?.error || messages[upload.status] || 'Your video couldn’t be saved. Please try again.');
        });
        upload.addEventListener('error', () => {
            showError('The connection dropped. Your video is still selected. Tap Upload video to try again.');
        });

        error.hidden = true;
        button.disabled = true;
        button.textContent = 'Uploading…';
        bar.removeAttribute('value');
        label.textContent = 'Keep this page open until we confirm your upload.';
        progress.hidden = false;
        upload.send(body);
    });
}
