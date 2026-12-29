import { Component, type ReactNode } from 'react'
import { LoadError } from './LoadError'

interface Props {
  /** Going to another page tries again. */
  path: string
  children: ReactNode
}

/** Keeps the header when a page breaks, such as when its code was replaced by a newer release. */
export class ErrorBoundary extends Component<Props, { path: string; hasFailed: boolean }> {
  state = { path: this.props.path, hasFailed: false }

  static getDerivedStateFromError() {
    return { hasFailed: true }
  }

  static getDerivedStateFromProps({ path }: Props, state: { path: string }) {
    return path === state.path ? null : { path, hasFailed: false }
  }

  render() {
    if (!this.state.hasFailed) return this.props.children
    return <LoadError message="This page could not be shown. The site may have been updated." onRetry={() => location.reload()} />
  }
}
