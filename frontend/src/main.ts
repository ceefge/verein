import { createApp } from 'vue';
import { createPinia } from 'pinia';
import App from './App.vue';
import { router } from './router';
import './styles.css';
import { installAbfangen } from './installieren';
import { serviceWorkerAnmelden } from './offline/netz';
import { warteschlangeStarten } from './offline/warteschlange';

installAbfangen();
serviceWorkerAnmelden();
warteschlangeStarten();

createApp(App).use(createPinia()).use(router).mount('#app');
