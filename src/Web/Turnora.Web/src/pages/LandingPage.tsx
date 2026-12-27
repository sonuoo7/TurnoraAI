import { Brand, Icon, SkipLink } from '../components/Interface'
import { VisitPreview } from '../components/VisitPreview'

import { Reveal } from '../components/Motion'

export function LandingPage() {
  return (
    <div className="landing">
      <SkipLink />
      <header className="public-head">
        <Brand />
        <nav aria-label="Main navigation">
          <a href="#visit-guide">Visit guide</a>
          <a className="btn dark" href="/catalog">
            Sign in <Icon name="arrow" />
          </a>
        </nav>
      </header>
      <main id="content" className="public-main">
        <section className="hero">
          <div className="hero-copy">
            <p className="kicker">
              <span className="rule" /> Service preparation
            </p>
            <h1>
              A clearer start
              <br />
              to <em>every visit.</em>
            </h1>
            <p className="lead">
              Find your service, see how long it takes, and know what to bring before you reach the counter.
            </p>
            <div className="actions">
              <a className="btn primary" href="/catalog">
                Open service catalog <Icon name="arrow" />
              </a>
              <a className="btn quiet" href="#visit-guide">
                Explore the guide
              </a>
            </div>
          </div>
          <VisitPreview />
        </section>
        <section id="visit-guide" className="guide">
          <div className="guide-title">
            <span className="rule" />
            <h2>Your visit guide</h2>
          </div>
          <Reveal><div className="guide-grid">
            <article>
              <Icon name="building" />
              <h3>Find your business</h3>
              <p>Use your business ID to open the catalog for your repair center or salon.</p>
            </article>
            <article>
              <Icon name="clock" />
              <h3>Plan your time</h3>
              <p>Browse services and compare the expected duration at the counter.</p>
            </article>
            <article>
              <Icon name="list" />
              <h3>Come prepared</h3>
              <p>Open a service to review its preparation checklist before you leave.</p>
            </article>
          </div></Reveal>
        </section>
      </main>
    </div>
  )
}
