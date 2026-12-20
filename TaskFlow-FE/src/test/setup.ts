import { configure } from '@testing-library/react'
import '@testing-library/jest-dom/vitest'
import { cleanup } from '@testing-library/react'
import { afterEach } from 'vitest'

afterEach(() => cleanup())

// Pages that load on demand are compiled on first use; a busy machine can need more than the default second.
configure({ asyncUtilTimeout: 5000 })
