import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { BrowserRouter, Route, Routes } from 'react-router'
import { ErrorBoundary } from './components/ErrorBoundary'
import { Layout } from './components/Layout'
import './index.css'
import { Availability } from './pages/Availability'
import { Casting } from './pages/Casting'
import { Contacts } from './pages/Contacts'
import { CorrectScript } from './pages/CorrectScript'
import { Cues } from './pages/Cues'
import { EventCallSheet } from './pages/EventCallSheet'
import { EventReport } from './pages/EventReport'
import { Home } from './pages/Home'
import { ImportContacts } from './pages/ImportContacts'
import { ImportScript } from './pages/ImportScript'
import { ImportItems } from './pages/ImportItems'
import { Inventory } from './pages/Inventory'
import { InventoryItem } from './pages/InventoryItem'
import { ItemsOut } from './pages/ItemsOut'
import { Invite } from './pages/Invite'
import { LabelLink, LabelledItem } from './pages/LabelLink'
import { Labels } from './pages/Labels'
import { LazyCalendar } from './pages/LazyCalendar'
import { MySchedule } from './pages/MySchedule'
import { NotFound } from './pages/NotFound'
import { Organization, People } from './pages/Organization'
import { OldScript } from './pages/OldScript'
import { Overview } from './pages/Overview'
import { Production } from './pages/Production'
import { Productions } from './pages/Productions'
import { PublishScript } from './pages/PublishScript'
import { ScanItem } from './pages/ScanItem'
import { Script } from './pages/Script'
import { ScriptVersions } from './pages/ScriptVersions'
import { SharedCallSheet } from './pages/SharedCallSheet'
import { ShowMode } from './pages/ShowMode'
import { StockCheck } from './pages/StockCheck'
import { StockChecks } from './pages/StockChecks'
import { Tasks } from './pages/Tasks'
import { Venues } from './pages/Venues'

const queryClient = new QueryClient()

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <QueryClientProvider client={queryClient}>
      <BrowserRouter>
        <Routes>
          {/* Outside the layout, because it must open without a network and with nobody signed in any more. */}
          <Route path="show/:orgId/:productionId" element={<ErrorBoundary path="show"><ShowMode /></ErrorBoundary>} />
          <Route element={<Layout />}>
            <Route index element={<Home />} />
            <Route path="orgs/:orgId" element={<Organization />}>
              <Route index element={<Overview />} />
              <Route path="productions" element={<Productions />} />
              <Route path="productions/:productionId" element={<Production />} />
              <Route path="productions/:productionId/tasks" element={<Tasks />} />
              <Route path="productions/:productionId/casting" element={<Casting />} />
              <Route path="productions/:productionId/cues" element={<Cues />} />
              <Route path="productions/:productionId/script" element={<Script />} />
              <Route path="productions/:productionId/script/import" element={<ImportScript />} />
              <Route path="productions/:productionId/script/versions/:versionId" element={<CorrectScript />} />
              <Route path="productions/:productionId/script/versions/:versionId/publish" element={<PublishScript />} />
              <Route path="productions/:productionId/script/versions" element={<ScriptVersions />} />
              <Route path="productions/:productionId/script/versions/:versionId/read" element={<OldScript />} />
              <Route path="calendar" element={<LazyCalendar />} />
              <Route path="calendar/events/:eventId" element={<EventCallSheet />} />
              <Route path="calendar/events/:eventId/report" element={<EventReport />} />
              <Route path="calendar/mine" element={<MySchedule />} />
              <Route path="calendar/venues" element={<Venues />} />
              <Route path="calendar/availability" element={<Availability />} />
              <Route path="inventory" element={<Inventory />} />
              <Route path="inventory/import" element={<ImportItems />} />
              <Route path="inventory/out" element={<ItemsOut />} />
              <Route path="inventory/scan" element={<ScanItem />} />
              <Route path="inventory/labels" element={<Labels />} />
              <Route path="inventory/label/:code" element={<LabelledItem />} />
              <Route path="inventory/stock-checks" element={<StockChecks />} />
              <Route path="inventory/stock-checks/:checkId" element={<StockCheck />} />
              <Route path="inventory/:itemId" element={<InventoryItem />} />
              <Route path="people" element={<People />} />
              <Route path="contacts" element={<Contacts />} />
              <Route path="contacts/import" element={<ImportContacts />} />
            </Route>
            <Route path="i/:compactId/:code" element={<LabelLink />} />
            <Route path="call-sheet" element={<SharedCallSheet />} />
            <Route path="invite" element={<Invite />} />
            <Route path="*" element={<NotFound />} />
          </Route>
        </Routes>
      </BrowserRouter>
    </QueryClientProvider>
  </StrictMode>,
)
