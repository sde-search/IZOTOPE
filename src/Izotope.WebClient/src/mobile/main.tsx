import React from 'react';
import { createRoot } from 'react-dom/client';
import './mobile.css';
import { MonitorApp } from './MonitorApp';

createRoot(document.getElementById('root')!).render(
  <React.StrictMode>
    <MonitorApp />
  </React.StrictMode>,
);
